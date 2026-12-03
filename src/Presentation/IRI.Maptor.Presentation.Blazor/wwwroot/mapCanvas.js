// Canvas2D compositor and gesture reader for MapCanvas.razor.
//
// C# owns all map/tile math (MapViewport, TileInfo) and hands over one batched draw list per
// change; this module turns the lists into pixels, caches the tile images, and reads the pointer.
//
// Panning is the one thing done here without C#: a drag only shifts the picture already drawn
// (a translate before painting), and C# is told the new position a few times per second and when
// the drag ends. Re-projecting every vertex and passing every path across the interop boundary on
// each mouse move is what made panning stutter.
//
// How the two sides stay in step: `panX/panY` is the total of all dragging since the map was
// created, in screen pixels. Every draw list C# sends says which pan total it was computed for,
// so the list is painted shifted by (current total - the list's total). A list that arrives late,
// or a drag that has moved on since, is still painted in the right place.

const MAX_CACHED_TILES = 512;
const CLICK_TOLERANCE = 4;       // pixels a press may move and still be a click
const PAN_REPORT_INTERVAL = 120; // ms between position reports to C# during a drag
const WHEEL_STEP = 60;           // accumulated wheel delta that makes one zoom level
const PINCH_STEP = 1.5;          // finger-distance ratio that makes one zoom level

export function init(canvasElement, dotNetRef) {
  const state = {
    canvas: canvasElement,
    ctx: canvasElement.getContext("2d"),
    dotNetRef,
    cache: new Map(),

    tiles: [], tilesPanX: 0, tilesPanY: 0,
    vectors: [], vectorsPanX: 0, vectorsPanY: 0,

    panX: 0, panY: 0,
    reportedPanX: 0, reportedPanY: 0,
    panReportBusy: false, panReportTimer: null,

    pointers: new Map(),
    movedSincePress: false,
    pressX: 0, pressY: 0,
    pinchDistance: 0,
    wheelSum: 0,

    redrawQueued: false,
    disposed: false,
    listeners: [],
  };

  // The container (not the canvas itself) drives layout size; the canvas's own width/height
  // attributes are set explicitly from C# in resize(), so we observe the parent instead of
  // creating a feedback loop by observing the canvas.
  const container = canvasElement.parentElement;
  state.resizeObserver = new ResizeObserver((entries) => {
    const entry = entries[0];
    if (!entry) return;
    const { width, height } = entry.contentRect;
    invoke(state, "OnCanvasResized", width, height);
  });
  state.resizeObserver.observe(container);

  listen(state, "pointerdown", (e) => onPointerDown(state, e));
  listen(state, "pointermove", (e) => onPointerMove(state, e));
  listen(state, "pointerup", (e) => onPointerEnd(state, e));
  listen(state, "pointercancel", (e) => onPointerEnd(state, e));
  listen(state, "click", (e) => onClick(state, e));
  listen(state, "dblclick", (e) => onDoubleClick(state, e));
  listen(state, "wheel", (e) => onWheel(state, e), { passive: false });

  return state;
}

export function dispose(state) {
  state.disposed = true;
  state.resizeObserver?.disconnect();
  clearTimeout(state.panReportTimer);

  for (const [type, handler, options] of state.listeners) {
    state.canvas.removeEventListener(type, handler, options);
  }
}

export function resize(state, width, height) {
  const dpr = window.devicePixelRatio || 1;
  state.canvas.width = Math.round(width * dpr);
  state.canvas.height = Math.round(height * dpr);
  state.canvas.style.width = `${width}px`;
  state.canvas.style.height = `${height}px`;
  state.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  redraw(state);
}

// Vector layers are stored separately from tiles and repainted by the same redraw(), so a tile
// finishing its download does not wipe the vectors drawn over it (and vice versa).
export function drawVectors(state, layers, panX, panY) {
  state.vectors = (layers || []).map(buildVectorLayer);
  state.vectorsPanX = panX || 0;
  state.vectorsPanY = panY || 0;
  requestRedraw(state);
}

export function drawTiles(state, tiles, panX, panY) {
  state.tiles = tiles || [];
  state.tilesPanX = panX || 0;
  state.tilesPanY = panY || 0;

  for (const tile of state.tiles) {
    const cached = state.cache.get(tile.key);

    if (cached) {
      // Re-inserted so the Map's order is "least recently drawn first", which is what the
      // trimming below removes.
      state.cache.delete(tile.key);
      state.cache.set(tile.key, cached);
      continue;
    }

    const img = new Image();
    // No crossOrigin/CORS mode here: tile.openstreetmap.org sends no Access-Control-Allow-Origin
    // header, so a CORS-mode request is rejected outright. drawImage() doesn't need CORS unless
    // the canvas is later read back (getImageData/toDataURL), which this module never does.
    // A tile that finishes loading after the viewport has already moved on must not paint
    // itself directly onto whatever is on screen now — it re-triggers a redraw of the current
    // tile list instead, so a stale image can only appear if it is still actually visible.
    img.onload = () => requestRedraw(state);
    // A tile that failed is forgotten, so the next draw that needs it asks for it again.
    img.onerror = () => {
      if (state.cache.get(tile.key) === img) state.cache.delete(tile.key);
    };
    img.src = tile.url;
    state.cache.set(tile.key, img);
  }

  // Without a limit every tile ever seen stays in memory for the life of the page.
  for (const key of state.cache.keys()) {
    if (state.cache.size <= MAX_CACHED_TILES) break;
    state.cache.delete(key);
  }

  requestRedraw(state);
}

// ---------------------------------------------------------------------------------------------
// Gestures
// ---------------------------------------------------------------------------------------------

function listen(state, type, handler, options) {
  state.canvas.addEventListener(type, handler, options);
  state.listeners.push([type, handler, options]);
}

function invoke(state, method, ...args) {
  if (state.disposed) return Promise.resolve();

  // A call that fails (the component went away mid-gesture) must not leave an unhandled rejection.
  return state.dotNetRef.invokeMethodAsync(method, ...args).catch(() => { });
}

function localPoint(state, e) {
  const rect = state.canvas.getBoundingClientRect();
  return { x: e.clientX - rect.left, y: e.clientY - rect.top };
}

function onPointerDown(state, e) {
  // Captured, so a drag that leaves the canvas (over a panel, out of the window) keeps going and
  // its release is still seen.
  try { state.canvas.setPointerCapture(e.pointerId); } catch { /* pointer already gone */ }

  const point = localPoint(state, e);
  state.pointers.set(e.pointerId, point);

  if (state.pointers.size === 1) {
    state.movedSincePress = false;
    state.pressX = point.x;
    state.pressY = point.y;
  } else {
    // A second finger: this is a pinch, never a click.
    state.movedSincePress = true;
    state.pinchDistance = pinchDistance(state);
  }
}

function onPointerMove(state, e) {
  const previous = state.pointers.get(e.pointerId);
  if (!previous) return;

  const before = centroid(state);
  const point = localPoint(state, e);
  state.pointers.set(e.pointerId, point);
  const after = centroid(state);

  if (Math.abs(point.x - state.pressX) > CLICK_TOLERANCE || Math.abs(point.y - state.pressY) > CLICK_TOLERANCE) {
    state.movedSincePress = true;
  }

  // One finger drags by its own movement, two fingers by the movement of the point between them.
  state.panX += after.x - before.x;
  state.panY += after.y - before.y;

  requestRedraw(state);
  schedulePanReport(state);

  if (state.pointers.size === 2 && state.pinchDistance > 0) {
    const distance = pinchDistance(state);
    const ratio = distance / state.pinchDistance;

    // The map only has whole zoom levels, so a pinch is read in steps.
    if (ratio >= PINCH_STEP || ratio <= 1 / PINCH_STEP) {
      state.pinchDistance = distance;
      invoke(state, "OnZoomGesture", ratio > 1 ? 1 : -1, after.x, after.y, state.panX, state.panY);
      markPanReported(state);
    }
  }
}

function onPointerEnd(state, e) {
  if (!state.pointers.delete(e.pointerId)) return;

  try { state.canvas.releasePointerCapture(e.pointerId); } catch { /* already released */ }

  if (state.pointers.size === 1) {
    // Back to one finger: carry on as a drag from where that finger is.
    state.pinchDistance = 0;
  }

  if (state.pointers.size === 0) reportPan(state);
}

function onClick(state, e) {
  // The release of a drag also raises "click"; so does the second press of a double-click
  // (detail 2), which is a zoom and not a selection.
  if (state.movedSincePress || e.detail > 1) return;

  const point = localPoint(state, e);
  invoke(state, "OnCanvasClicked", point.x, point.y, state.panX, state.panY);
  markPanReported(state);
}

function onDoubleClick(state, e) {
  e.preventDefault();

  const point = localPoint(state, e);
  invoke(state, "OnZoomGesture", 1, point.x, point.y, state.panX, state.panY);
  markPanReported(state);
}

function onWheel(state, e) {
  e.preventDefault();

  // Horizontal-only scrolling (trackpad shift-scroll) is not a zoom gesture.
  if (e.deltaY === 0) return;

  // Lines and pages are turned into pixels, and the deltas are added up: a mouse wheel sends one
  // large delta per notch, a trackpad many small ones, and both should zoom at a similar pace.
  const scale = e.deltaMode === 1 ? 33 : e.deltaMode === 2 ? 300 : 1;
  state.wheelSum += e.deltaY * scale;

  if (Math.abs(state.wheelSum) < WHEEL_STEP) return;

  const step = state.wheelSum < 0 ? 1 : -1;
  state.wheelSum = 0;

  const point = localPoint(state, e);
  invoke(state, "OnZoomGesture", step, point.x, point.y, state.panX, state.panY);
  markPanReported(state);
}

function centroid(state) {
  let x = 0, y = 0;

  for (const point of state.pointers.values()) {
    x += point.x;
    y += point.y;
  }

  const count = state.pointers.size || 1;
  return { x: x / count, y: y / count };
}

function pinchDistance(state) {
  const [a, b] = [...state.pointers.values()];
  return a && b ? Math.hypot(a.x - b.x, a.y - b.y) : 0;
}

// Every call into C# carries the pan total, so C# is up to date before it uses a screen position.
function markPanReported(state) {
  state.reportedPanX = state.panX;
  state.reportedPanY = state.panY;
}

function schedulePanReport(state) {
  if (state.panReportTimer !== null) return;

  state.panReportTimer = setTimeout(() => {
    state.panReportTimer = null;
    reportPan(state);
  }, PAN_REPORT_INTERVAL);
}

function reportPan(state) {
  if (state.panX === state.reportedPanX && state.panY === state.reportedPanY) return;

  // One report at a time: C# answers each with fresh draw lists, and a queue of reports would
  // make it compute lists nobody will see.
  if (state.panReportBusy) {
    schedulePanReport(state);
    return;
  }

  state.panReportBusy = true;
  markPanReported(state);

  invoke(state, "OnPanned", state.panX, state.panY).then(() => {
    state.panReportBusy = false;

    if (state.panX !== state.reportedPanX || state.panY !== state.reportedPanY) schedulePanReport(state);
  });
}

// ---------------------------------------------------------------------------------------------
// Painting
// ---------------------------------------------------------------------------------------------

// Several things can ask for a repaint in the same frame (a drag, a tile landing, a new list);
// they are folded into one.
function requestRedraw(state) {
  if (state.redrawQueued) return;

  state.redrawQueued = true;

  requestAnimationFrame(() => {
    state.redrawQueued = false;
    if (!state.disposed) redraw(state);
  });
}

function redraw(state) {
  const { ctx, canvas } = state;
  const dpr = window.devicePixelRatio || 1;
  const width = canvas.width / dpr;
  const height = canvas.height / dpr;

  ctx.fillStyle = "#dbe4e6";
  ctx.fillRect(0, 0, width, height);

  ctx.save();
  ctx.translate(state.panX - state.tilesPanX, state.panY - state.tilesPanY);

  for (const tile of state.tiles) {
    const img = state.cache.get(tile.key);
    if (img && img.complete && img.naturalWidth > 0) {
      ctx.drawImage(img, tile.x, tile.y, tile.width, tile.height);
    }
  }

  ctx.restore();

  ctx.save();
  ctx.translate(state.panX - state.vectorsPanX, state.panY - state.vectorsPanY);
  drawVectorLayers(ctx, state.vectors);
  ctx.restore();
}

// C# hands over flat [x0,y0,x1,y1,…] paths already in screen pixels. They are turned into one
// Path2D per layer here, once per list: a repaint during a drag then only strokes ready-made
// paths, and a layer of thousands of parts costs one fill/stroke pair instead of thousands.
function buildVectorLayer(layer) {
  const path2d = new Path2D();
  const paths = layer.paths || [];
  let isEmpty = true;

  if (layer.kind === "point") {
    const radius = layer.pointRadius ?? 4;

    const shape = layer.pointShape || "circle";

    for (const path of paths) {
      for (let i = 0; i + 1 < path.length; i += 2) {
        addPointSymbol(path2d, shape, path[i], path[i + 1], radius);
        isEmpty = false;
      }
    }
  } else {
    for (const path of paths) {
      if (path.length < 4) continue;

      path2d.moveTo(path[0], path[1]);

      for (let i = 2; i + 1 < path.length; i += 2) {
        path2d.lineTo(path[i], path[i + 1]);
      }

      if (layer.kind === "polygon") path2d.closePath();
      isEmpty = false;
    }
  }

  return {
    kind: layer.kind,
    fill: layer.fill,
    stroke: layer.stroke,
    lineWidth: layer.lineWidth,
    alpha: layer.alpha ?? 1,
    dash: layer.dash,
    labels: layer.labels,
    path2d,
    isEmpty,
  };
}

function drawVectorLayers(ctx, layers) {
  if (!layers || layers.length === 0) return;

  ctx.lineJoin = "round";
  ctx.lineCap = "round";

  for (const layer of layers) {
    ctx.globalAlpha = layer.alpha;

    if (!layer.isEmpty) {
      if (layer.kind !== "polyline" && layer.fill && layer.fill !== "transparent") {
        ctx.fillStyle = layer.fill;
        ctx.fill(layer.path2d);
      }

      if (layer.stroke && layer.stroke !== "transparent" && layer.lineWidth > 0) {
        ctx.strokeStyle = layer.stroke;
        ctx.lineWidth = layer.lineWidth;
        ctx.setLineDash(layer.dash || []);
        ctx.stroke(layer.path2d);
      }
    }

  }

  ctx.setLineDash([]);

  // Labels are written after every layer's shapes, so a layer drawn on top never covers the
  // text of one below it.
  for (const layer of layers) {
    if (!layer.labels) continue;

    ctx.globalAlpha = layer.alpha;
    drawLabels(ctx, layer.labels);
  }

  ctx.globalAlpha = 1;
}

// One point symbol added to a layer's path. "cross" and "x" are made of bars with a little
// thickness, so they show whether the layer fills, outlines, or both.
function addPointSymbol(path2d, shape, x, y, r) {
  switch (shape) {
    case "square":
      path2d.rect(x - r, y - r, 2 * r, 2 * r);
      break;

    case "triangle":
      path2d.moveTo(x, y - r);
      path2d.lineTo(x + r, y + r);
      path2d.lineTo(x - r, y + r);
      path2d.closePath();
      break;

    case "star":
      for (let i = 0; i < 10; i++) {
        const radius = i % 2 === 0 ? r : r * 0.45;
        const angle = -Math.PI / 2 + (i * Math.PI) / 5;
        const px = x + radius * Math.cos(angle);
        const py = y + radius * Math.sin(angle);
        if (i === 0) path2d.moveTo(px, py); else path2d.lineTo(px, py);
      }
      path2d.closePath();
      break;

    case "cross":
    case "x": {
      const t = Math.max(1, r * 0.3);
      const turn = shape === "x" ? Math.PI / 4 : 0;
      addBar(path2d, x, y, r, t, turn);
      addBar(path2d, x, y, r, t, turn + Math.PI / 2);
      break;
    }

    default:
      path2d.moveTo(x + r, y);
      path2d.arc(x, y, r, 0, Math.PI * 2);
      break;
  }
}

// A bar of half-length r and half-thickness t through (x, y), turned by `angle`.
function addBar(path2d, x, y, r, t, angle) {
  const cos = Math.cos(angle), sin = Math.sin(angle);
  const corners = [[-r, -t], [r, -t], [r, t], [-r, t]];

  corners.forEach(([cx, cy], i) => {
    const px = x + cx * cos - cy * sin;
    const py = y + cx * sin + cy * cos;
    if (i === 0) path2d.moveTo(px, py); else path2d.lineTo(px, py);
  });

  path2d.closePath();
}

// Label text with a light outline under it, so it reads on any base map. Where each label goes
// is decided in C# (VectorLabelProjector); here a label is written centred on its point, turned
// by its angle (a label along a line) and in as many lines as its text has.
function drawLabels(ctx, labels) {
  const items = labels.items;
  if (!items || items.length === 0) return;

  // the font of the page the map is on, unless the layer names one
  const family = labels.font || getComputedStyle(ctx.canvas).fontFamily || "Tahoma, sans-serif";

  ctx.font = `${labels.size}px ${family}`;
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  ctx.direction = "rtl";
  ctx.lineJoin = "round";
  ctx.setLineDash([]);
  ctx.strokeStyle = labels.halo || "rgba(255,255,255,0.9)";
  ctx.lineWidth = 3;
  ctx.fillStyle = labels.color;

  // the same line height the placement counted with (VectorLabelProjector.LineHeightFactor)
  const lineHeight = labels.size * 1.3;

  for (const item of items) {
    if (item.angle) {
      ctx.save();
      ctx.translate(item.x, item.y);
      ctx.rotate((item.angle * Math.PI) / 180);
      writeLabel(ctx, item.text, 0, 0, lineHeight);
      ctx.restore();
    } else {
      writeLabel(ctx, item.text, item.x, item.y, lineHeight);
    }
  }
}

function writeLabel(ctx, text, x, y, lineHeight) {
  if (text.indexOf("\n") < 0) {
    ctx.strokeText(text, x, y);
    ctx.fillText(text, x, y);
    return;
  }

  const lines = text.split("\n");

  let lineY = y - ((lines.length - 1) * lineHeight) / 2;

  for (const line of lines) {
    ctx.strokeText(line, x, lineY);
    ctx.fillText(line, x, lineY);
    lineY += lineHeight;
  }
}
