using System;
using System.Linq;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

public class TextSymbolizerViewModel : SymbolizerViewModelBase
{
    public override string SymbolizerType => "Text";

    private string _labelPropertyName = "";
    public string LabelPropertyName
    {
        get => _labelPropertyName;
        set
        {
            _labelPropertyName = value ?? "";
            RaisePropertyChanged();
        }
    }

    private string? _fieldToAdd;
    /// <summary>
    /// A field picked to go into the label's text: it is added to <see cref="LabelPropertyName"/>
    /// in braces (a text that was one plain field becomes a template of both), and the pick is cleared.
    /// </summary>
    public string? FieldToAdd
    {
        get => _fieldToAdd;
        set
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                var current = LabelPropertyName.Trim();

                if (current.Length == 0)
                    LabelPropertyName = value;
                else if (LabelTemplate.IsTemplate(current))
                    LabelPropertyName = current + " " + LabelTemplate.ForField(value);
                else
                    LabelPropertyName = LabelTemplate.ForField(current) + " " + LabelTemplate.ForField(value);
            }

            _fieldToAdd = null;
            RaisePropertyChanged();
        }
    }

    private string _fontFamily = "Arial";
    public string FontFamily
    {
        get => _fontFamily;
        set
        {
            _fontFamily = value ?? "Arial";
            RaisePropertyChanged();
        }
    }

    private double _fontSize = 10;
    public double FontSize
    {
        get => _fontSize;
        set
        {
            _fontSize = Math.Max(1, value);
            RaisePropertyChanged();
        }
    }

    private Sld_FontStyle _fontStyle = Sld_FontStyle.Normal;
    public Sld_FontStyle FontStyle
    {
        get => _fontStyle;
        set
        {
            _fontStyle = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsItalic));
        }
    }

    private Sld_FontWeight _fontWeight = Sld_FontWeight.Normal;
    public Sld_FontWeight FontWeight
    {
        get => _fontWeight;
        set
        {
            _fontWeight = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsBold));
        }
    }

    /// <summary>The halo's full width in the editor's preview: twice the SLD radius, none while it is off (not saved).</summary>
    public double PreviewHaloWidth => EnableHalo ? HaloRadius * 2 : 0;

    /// <summary>The editor's bold toggle over <see cref="FontWeight"/>.</summary>
    public bool IsBold
    {
        get => FontWeight == Sld_FontWeight.Bold;
        set => FontWeight = value ? Sld_FontWeight.Bold : Sld_FontWeight.Normal;
    }

    /// <summary>
    /// The editor's italic toggle over <see cref="FontStyle"/>; an oblique font loaded from an SLD shows as
    /// italic and stays oblique until the toggle is used.
    /// </summary>
    public bool IsItalic
    {
        get => FontStyle != Sld_FontStyle.Normal;
        set => FontStyle = value ? Sld_FontStyle.Italic : Sld_FontStyle.Normal;
    }

    private System.Windows.Media.Color _fontColor = System.Windows.Media.Colors.Black;
    public System.Windows.Media.Color FontColor
    {
        get => _fontColor;
        set
        {
            _fontColor = value;
            RaisePropertyChanged();
        }
    }

    private bool _enableHalo = false;
    public bool EnableHalo
    {
        get => _enableHalo;
        set
        {
            _enableHalo = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(PreviewHaloWidth));
        }
    }

    private double _haloRadius = 1.0;
    public double HaloRadius
    {
        get => _haloRadius;
        set
        {
            _haloRadius = Math.Max(0, value);
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(PreviewHaloWidth));
        }
    }

    private System.Windows.Media.Color _haloColor = System.Windows.Media.Colors.White;
    public System.Windows.Media.Color HaloColor
    {
        get => _haloColor;
        set
        {
            _haloColor = value;
            RaisePropertyChanged();
        }
    }

    private double _haloOpacity = 1.0;
    public double HaloOpacity
    {
        get => _haloOpacity;
        set
        {
            _haloOpacity = Math.Clamp(value, 0.0, 1.0);
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(PreviewHaloWidth));
        }
    }

    #region Placement (the editor's fields over LabelPlacementOptions)

    private bool _isAutomaticPosition = true;
    /// <summary>The position is chosen from the feature (beside a point, along a line, inside a polygon).</summary>
    public bool IsAutomaticPosition
    {
        get => _isAutomaticPosition;
        set
        {
            _isAutomaticPosition = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsFixedPosition));
        }
    }

    /// <summary>The fields of a fixed position (anchor, offset, other sides) apply.</summary>
    public bool IsFixedPosition => !IsAutomaticPosition;

    // the SLD anchor behind the grid: the point of the label's box that sits on the feature's point
    private double _anchorX = 0.5;

    private double _anchorY = 0.5;

    /// <summary>The grid cell of a fixed position; picking one replaces an anchor that was on no cell.</summary>
    public LabelAnchorCell Anchor
    {
        get => GetCell(_anchorX, _anchorY);
        set
        {
            if (value == LabelAnchorCell.Custom)
                return;

            // a label on the left of its point has its right edge on it, one above has its bottom edge on it
            _anchorX = 1 - (int)value % 3 / 2.0;
            _anchorY = (int)value / 3 / 2.0;

            RaisePropertyChanged();
        }
    }

    private static LabelAnchorCell GetCell(double anchorX, double anchorY)
    {
        var column = (1 - anchorX) * 2;
        var row = anchorY * 2;

        var isOnGrid = Math.Abs(column - Math.Round(column)) < 1e-6 && Math.Abs(row - Math.Round(row)) < 1e-6 &&
                       column > -0.5 && column < 2.5 && row > -0.5 && row < 2.5;

        return isOnGrid ? (LabelAnchorCell)((int)Math.Round(row) * 3 + (int)Math.Round(column)) : LabelAnchorCell.Custom;
    }

    private double _offsetX;
    /// <summary>Pixels to the right.</summary>
    public double OffsetX
    {
        get => _offsetX;
        set
        {
            _offsetX = value;
            RaisePropertyChanged();
        }
    }

    private double _offsetY;
    /// <summary>Pixels upwards (SLD's displacement).</summary>
    public double OffsetY
    {
        get => _offsetY;
        set
        {
            _offsetY = value;
            RaisePropertyChanged();
        }
    }

    private bool _tryOtherSides;
    public bool TryOtherSides
    {
        get => _tryOtherSides;
        set
        {
            _tryOtherSides = value;
            RaisePropertyChanged();
        }
    }

    private bool _followLine = true;
    public bool FollowLine
    {
        get => _followLine;
        set
        {
            _followLine = value;
            RaisePropertyChanged();
        }
    }

    private double _spaceAround = 2;
    public double SpaceAround
    {
        get => _spaceAround;
        set
        {
            _spaceAround = Math.Max(0, value);
            RaisePropertyChanged();
        }
    }

    private string _priorityField = "";
    /// <summary>The attribute whose higher values are labelled first; empty: larger features first.</summary>
    public string PriorityField
    {
        get => _priorityField;
        set
        {
            _priorityField = value ?? "";
            RaisePropertyChanged();
        }
    }

    private double _repeatDistance = LabelPlacementOptions.DefaultLineRepeatDistance;
    public double RepeatDistance
    {
        get => _repeatDistance;
        set
        {
            _repeatDistance = Math.Max(0, value);
            RaisePropertyChanged();
        }
    }

    private double _wrapWidth;
    /// <summary>Pixels; 0 keeps a label on one line.</summary>
    public double WrapWidth
    {
        get => _wrapWidth;
        set
        {
            _wrapWidth = Math.Max(0, value);
            RaisePropertyChanged();
        }
    }

    private bool _allowOverlap;
    public bool AllowOverlap
    {
        get => _allowOverlap;
        set
        {
            _allowOverlap = value;
            RaisePropertyChanged();
        }
    }

    private LabelPlacementOptions CreatePlacement() => new LabelPlacementOptions
    {
        AutoPosition = IsAutomaticPosition,
        AnchorX = _anchorX,
        AnchorY = _anchorY,
        DisplacementX = OffsetX,
        DisplacementY = OffsetY,
        TryOtherPositions = IsFixedPosition && TryOtherSides,
        FollowLine = FollowLine,
        Margin = SpaceAround,
        PriorityAttribute = string.IsNullOrWhiteSpace(PriorityField) ? null : PriorityField.Trim(),
        LineRepeatDistance = RepeatDistance,
        AllowOverlap = AllowOverlap,
        WrapWidth = WrapWidth,
    };

    // a placement that says nothing: left out of the SLD, which then stays as short as it was
    private static bool IsDefault(LabelPlacementOptions placement)
    {
        var standard = new LabelPlacementOptions();

        return placement.AutoPosition &&
               placement.FollowLine &&
               !placement.AllowOverlap &&
               placement.PriorityAttribute is null &&
               placement.WrapWidth == standard.WrapWidth &&
               placement.Margin == standard.Margin &&
               placement.LineRepeatDistance == standard.LineRepeatDistance;
    }

    private void ReadPlacement(LabelPlacementOptions placement)
    {
        IsAutomaticPosition = placement.AutoPosition;

        _anchorX = placement.AnchorX;
        _anchorY = placement.AnchorY;
        RaisePropertyChanged(nameof(Anchor));

        OffsetX = placement.DisplacementX;
        OffsetY = placement.DisplacementY;
        TryOtherSides = placement.TryOtherPositions;
        FollowLine = placement.FollowLine;
        SpaceAround = placement.Margin;
        PriorityField = placement.PriorityAttribute ?? "";
        RepeatDistance = placement.LineRepeatDistance;
        AllowOverlap = placement.AllowOverlap;
        WrapWidth = placement.WrapWidth;
    }

    #endregion

    // What the editor has no fields for: a LinePlacement's own content and the vendor options
    // that are not about placement. Kept as read, so opening an SLD in the editor and saving it
    // does not drop them.
    private LinePlacement? _linePlacement;

    private System.Collections.Generic.List<VendorOption> _vendorOptions = new();

    public override Symbolizer ToSymbolizer()
    {
        var font = new Font
        {
            CssParameters = new System.Collections.Generic.List<CssParameter>
            {
                new CssParameter
                {
                    Name = SldHelper.CssParameter_FontFamily,
                    Value = FontFamily
                },
                new CssParameter
                {
                    Name = SldHelper.CssParameter_FontSize,
                    Value = FontSize.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                },
                new CssParameter
                {
                    Name = SldHelper.CssParameter_FontStyle,
                    Value = FontStyle.ToString().ToLowerInvariant()
                },
                new CssParameter
                {
                    Name = SldHelper.CssParameter_FontWeight,
                    Value = FontWeight.ToString().ToLowerInvariant()
                }
            }
        };

        var fill = new Fill
        {
            CssParameters = new System.Collections.Generic.List<CssParameter>
            {
                new CssParameter
                {
                    Name = SldHelper.CssParameter_Fill,
                    Value = SldColorHelper.ToHex(FontColor)
                }
            }
        };

        var symbolizer = new TextSymbolizer
        {
            Font = font,
            Fill = fill,
            VendorOptions = new System.Collections.Generic.List<VendorOption>(_vendorOptions),
        };

        // a field name, or a template of text and fields
        SldLabelTemplate.Write(symbolizer, LabelPropertyName);

        var placement = CreatePlacement();

        // the same writer the map's own styles go through
        if (!IsDefault(placement))
            SldExtensions.WriteLabelPlacement(symbolizer, placement);

        if (IsAutomaticPosition && FollowLine && _linePlacement is not null)
            symbolizer.LabelPlacement = new LabelPlacement { LinePlacement = _linePlacement };

        if (EnableHalo)
        {
            symbolizer.Halo = new Halo
            {
                Radius = new ParameterValueType
                {
                    Value = HaloRadius.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                },
                Fill = new Fill
                {
                    CssParameters = new System.Collections.Generic.List<CssParameter>
                    {
                        new CssParameter
                        {
                            Name = SldHelper.CssParameter_Fill,
                            Value = SldColorHelper.ToHex(HaloColor)
                        },
                        new CssParameter
                        {
                            Name = SldHelper.CssParameter_FillOpacity,
                            Value = HaloOpacity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                        }
                    }
                }
            };
        }

        if (!string.IsNullOrWhiteSpace(GeometryPropertyName))
        {
            symbolizer.Geometry = new Geometry { PropertyName = GeometryPropertyName };
        }

        return symbolizer;
    }

    public override void FromSymbolizer(Symbolizer symbolizer)
    {
        if (symbolizer is not TextSymbolizer textSymbolizer)
            return;

        GeometryPropertyName = textSymbolizer.Geometry?.PropertyName;
        LabelPropertyName = SldLabelTemplate.Read(textSymbolizer);

        ReadPlacement(SldExtensions.ParseLabelPlacement(textSymbolizer) ?? new LabelPlacementOptions());

        _linePlacement = textSymbolizer.LabelPlacement?.LinePlacement;

        _vendorOptions = textSymbolizer.VendorOptions?
            .Where(option => !SldExtensions.PlacementVendorOptions.Contains(option.Name, StringComparer.OrdinalIgnoreCase))
            .Where(option => !string.Equals(option.Name, SldLabelTemplate.VendorOptionName, StringComparison.OrdinalIgnoreCase))
            .ToList() ?? new();

        if (textSymbolizer.Font != null)
        {
            var fontFamilyParam = textSymbolizer.Font.GetParameter(SldHelper.CssParameter_FontFamily);
            if (fontFamilyParam != null)
                FontFamily = fontFamilyParam.Value;

            var fontSizeParam = textSymbolizer.Font.GetParameter(SldHelper.CssParameter_FontSize);
            if (fontSizeParam?.DoubleValue.HasValue == true)
                FontSize = fontSizeParam.DoubleValue.Value;

            var fontStyleParam = textSymbolizer.Font.GetParameter(SldHelper.CssParameter_FontStyle);
            if (fontStyleParam?.FontStyle.HasValue == true)
                FontStyle = fontStyleParam.FontStyle.Value;

            var fontWeightParam = textSymbolizer.Font.GetParameter(SldHelper.CssParameter_FontWeight);
            if (fontWeightParam?.FontWeight.HasValue == true)
                FontWeight = fontWeightParam.FontWeight.Value;
        }

        if (textSymbolizer.Fill != null)
        {
            var fillParam = textSymbolizer.Fill.GetParameter(SldHelper.CssParameter_Fill);
            if (fillParam != null && SldColorHelper.TryParseHexColor(fillParam.Value, out var fontColor))
                FontColor = fontColor;
        }

        if (textSymbolizer.Halo != null)
        {
            EnableHalo = true;

            if (double.TryParse(textSymbolizer.Halo.Radius?.Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var radius))
                HaloRadius = radius;

            if (textSymbolizer.Halo.Fill != null)
            {
                var haloFillParam = textSymbolizer.Halo.Fill.GetParameter(SldHelper.CssParameter_Fill);
                if (haloFillParam != null && SldColorHelper.TryParseHexColor(haloFillParam.Value, out var haloColor))
                    HaloColor = haloColor;

                var haloOpacityParam = textSymbolizer.Halo.Fill.GetParameter(SldHelper.CssParameter_FillOpacity);
                if (haloOpacityParam?.DoubleValue.HasValue == true)
                    HaloOpacity = haloOpacityParam.DoubleValue.Value;
            }
        }
    }
}

