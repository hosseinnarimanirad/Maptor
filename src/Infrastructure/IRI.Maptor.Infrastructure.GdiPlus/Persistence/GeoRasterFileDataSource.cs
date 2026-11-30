using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Model;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;

namespace IRI.Maptor.Infrastructure.GdiPlus;

public class GeoRasterFileDataSource : RasterDataSource
{
    GeoReferencedImage geoRaster = GeoReferencedImage.NaN;

    private string? _imageFileName;

    private int _srid;

    public override int Srid => _srid;

    private DataSourceKind _dataSourceKind = DataSourceKind.Worldfile;
    public override DataSourceKind DataSourceKind => _dataSourceKind;

    public override SourceLocation? Location => string.IsNullOrEmpty(_imageFileName) ? null : new FileLocation { Path = _imageFileName };

    public GeoRasterFileDataSource()
    {
    }

    //private GeoRasterFileDataSource(string imageFileName, int srid)
    //{
    //    this.geoRaster = IRI.Maptor.Infrastructure.GdiPlus.WorldfileFormat.WorldfileManager.ReadWorldfile(imageFileName, srid);

    //    this.WebMercatorExtent = geoRaster.GeodeticWgs84BoundingBox.Transform(i => MapProjects.GeodeticWgs84ToWebMercator(i));
    //}

    public GeoRasterFileDataSource(GeoReferencedImage image, DataSourceKind kind)
    {
        this.geoRaster = image;

        this._dataSourceKind = kind;

        this.WebMercatorExtent = geoRaster.GeodeticWgs84BoundingBox.Transform(i => MapProjects.GeodeticWgs84ToWebMercator(i));

        // Constructed directly from an already loaded image.
        IsLoaded = true;
    }

    //public static GeoRasterFileDataSource Create(string imageFileName, int srid)
    //{
    //    try
    //    {
    //        return new GeoRasterFileDataSource(imageFileName, srid);
    //    }
    //    catch (Exception ex)
    //    {
    //        return null;
    //    }
    //}

    public GeoRasterFileDataSource(string imageFileName, DataSourceKind kind, int srid)
    {
        this._dataSourceKind = kind;

        _imageFileName = imageFileName;
        _srid = srid;

    }

    /// <summary>
    /// Asynchronously loads the worldfile and initializes the raster.
    /// Sets IsBusy while loading, HasError on failure, and IsLoaded on success.
    /// </summary>
    public override async Task<bool> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (IsLoaded)
            return true;

        if (string.IsNullOrWhiteSpace(_imageFileName))
            throw new InvalidOperationException("Image file name is not specified for GeoRasterFileDataSource.");

        IsInitializing = true;
        HasError = false;

        try
        {
            var geo = await IRI.Maptor.Infrastructure.GdiPlus.WorldfileFormat.WorldfileManager.ReadWorldfileAsync(_imageFileName, _srid);

            if (geo is null)
            {
                HasError = true;
                return false;
            }

            geoRaster = geo;
            WebMercatorExtent = geo.GeodeticWgs84BoundingBox.Transform(i => MapProjects.GeodeticWgs84ToWebMercator(i));

            IsLoaded = true;

            return true;
        }
        catch
        {
            HasError = true;
            throw;
        }
        finally
        {
            IsInitializing = false;
        }
    }

    public static async Task<GeoRasterFileDataSource?> CreateAsync(string imageFileName, DataSourceKind kind, int srid)
    {
        var result = new GeoRasterFileDataSource(imageFileName, kind, srid);

        var loaded = await result.LoadAsync();

        return loaded ? result : null;
    }

    /// <summary>
    /// An elevation grid (Esri ASCII grid, <c>.asc</c>/<c>.grd</c>) as a shaded picture
    /// (<see cref="Core.Spatial.IO.ElevationGridPicture"/>). <paramref name="srid"/> is the grid's CRS, which the
    /// file does not name; the source keeps it and the file name, so a project can add it again.
    /// </summary>
    public static Task<GeoRasterFileDataSource> CreateFromElevationGridAsync(string gridFileName, int srid)
    {
        return Task.Run(() =>
        {
            var srs = SrsBase.Create(srid) ?? throw new NotSupportedException($"EPSG:{srid} is not supported.");

            var grid = new Core.Spatial.IO.GRDFileFormat(gridFileName);

            var picture = Core.Spatial.IO.ElevationGridPicture.Create(grid, srs);

            var png = Helpers.BgraPng.Encode(picture.Width, picture.Height, picture.Bgra);

            var wgs84Extent = picture.WebMercatorExtent.Transform(MapProjects.WebMercatorToGeodeticWgs84);

            return new GeoRasterFileDataSource(new GeoReferencedImage(png, wgs84Extent), DataSourceKind.Grd)
            {
                _imageFileName = gridFileName,
                _srid = srid,
            };
        });
    }

    public GeoReferencedImage Get(BoundingBox boundingBox)//, Func<string, GeoReferencedImage> func)
    {
        if (this.WebMercatorExtent.Intersects(boundingBox))
            return geoRaster;

        else
            return GeoReferencedImage.NaN;

        //try
        //{
        //    var result = IRI.Maptor.Infrastructure.WorldfileFormat.WorldfileManager.ReadWorldfile(this.imageFileName);

        //    this.Extent = result.GeodeticWgs84BoundingBox.Transform(i => IRI.Maptor.Core.SpatialReferenceSystem.Projection.GeodeticToMercator(i));

        //    return result;
        //}
        //catch (Exception ex)
        //{
        //    throw new NotImplementedException();
        //}
    }

}
