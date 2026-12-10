using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Samples.Versioning.Model;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Samples.Versioning;

/// <summary>
/// Creates, fills and drops the sample database. The server comes from the
/// <c>MAPTOR_SQLSERVER_TEST_CONNECTION</c> environment variable, or SQL Server LocalDB when it is not set.
/// All data is made up: a small water network placed near Lyon, France.
/// </summary>
public static class SampleDatabase
{
    public const string EnvironmentVariable = "MAPTOR_SQLSERVER_TEST_CONNECTION";

    private const string DefaultServerConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";

    /// <summary>Layer keys are fixed identifiers a client stores; they never change once handed out.</summary>
    public static readonly Guid WaterPipeLayerKey = new("5D1E7C10-0A4B-4F6E-9C21-7B1E5A2D0001");

    public static readonly Guid PumpStationLayerKey = new("5D1E7C10-0A4B-4F6E-9C21-7B1E5A2D0002");

    public const int SeededPipeCount = 12;

    public const int SeededStationCount = 4;

    private static readonly Lazy<string?> _unavailableReason = new(ProbeServer);

    public static string ServerConnectionString { get; } =
        Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } fromEnvironment
            ? fromEnvironment
            : DefaultServerConnectionString;

    /// <summary>Null when the server answers; otherwise why the sample cannot run.</summary>
    public static string? UnavailableReason => _unavailableReason.Value;

    public static string ConnectionStringFor(string databaseName)
        => new SqlConnectionStringBuilder(ServerConnectionString) { InitialCatalog = databaseName }.ConnectionString;

    /// <summary>
    /// Creates the database with its tables, the seed features and the versioning registry:
    /// <see cref="WaterPipe"/> under versioning, <see cref="PumpStation"/> registered but switched off.
    /// </summary>
    public static async Task<string> CreateAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        await DropAsync(databaseName, cancellationToken);

        var connectionString = ConnectionStringFor(databaseName);

        await using var context = new SampleVersioningContext(connectionString);

        await context.Database.EnsureCreatedAsync(cancellationToken);

        Seed(context);

        await context.SaveChangesAsync(cancellationToken);

        await VersioningRegistryInitializer.InitializeAsync(
            context,
            new[]
            {
                new VersionedLayerSeed(WaterPipeLayerKey, nameof(WaterPipe), "Water pipes"),
                new VersionedLayerSeed(PumpStationLayerKey, nameof(PumpStation), "Pump stations"),
            },
            cancellationToken);

        await SetVersioningEnabledAsync(context, nameof(WaterPipe), true, cancellationToken);

        return connectionString;
    }

    /// <summary>Switches a registered layer on or off, the way an administrator would, and tells the write gate.</summary>
    public static async Task SetVersioningEnabledAsync(
        SampleVersioningContext context, string entityName, bool enabled, CancellationToken cancellationToken = default)
    {
        var layer = await context.Set<VersionedLayer>().SingleAsync(l => l.EntityName == entityName, cancellationToken);

        layer.IsVersioningEnabled = enabled;
        layer.EnabledAt = enabled ? DateTime.UtcNow : null;

        await context.SaveChangesAsync(cancellationToken);

        VersionedLayerGate.InvalidateCache();
    }

    public static async Task DropAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        SqlConnection.ClearAllPools();

        await using var connection = new SqlConnection(ServerConnectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();

        // the name is the caller's own constant plus a random suffix, never user input
        command.CommandText =
            $"IF DB_ID(N'{databaseName}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE [{databaseName}]; END";

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ seed

    /// <summary>The line of seeded pipe <paramref name="number"/> (1-based), in WGS84.</summary>
    public static Geometry<Point> PipeLine(int number, double shiftDegrees = 0)
    {
        // short separate segments along a street grid; pipes 11 and 12 share an end point (a junction)
        var west = 4.80 + (number - 1) * 0.01 + shiftDegrees;

        if (number == SeededPipeCount)
            west = 4.80 + (number - 2) * 0.01 + 0.004 + shiftDegrees;

        return Line(west, 45.70, west + 0.004, 45.704);
    }

    public static Geometry<Point> Line(double x1, double y1, double x2, double y2)
        => Geometry<Point>.CreatePointOrLineString(
            new List<Point> { new(x1, y1), new(x2, y2) }, SridHelper.GeodeticWGS84);

    public static Geometry<Point> PointAt(double x, double y)
        => Geometry<Point>.CreatePointOrLineString(new List<Point> { new(x, y) }, SridHelper.GeodeticWGS84);

    private static void Seed(SampleVersioningContext context)
    {
        var materials = new[] { "Ductile iron", "PVC", "Steel", "HDPE" };
        var installed = new DateTime(2012, 3, 1, 0, 0, 0, DateTimeKind.Utc);

        for (int number = 1; number <= SeededPipeCount; number++)
        {
            context.WaterPipes.Add(new WaterPipe
            {
                Name = $"Main {number:00}",
                DiameterMm = 100 + 50 * (number % 5),
                Material = materials[number % materials.Length],
                PressureBar = 4.5 + number * 0.25,
                InstalledAt = installed.AddMonths(number * 7),
                IsActive = true,
                SHAPE = PipeLine(number),
                CreatedAt = installed,
            });
        }

        for (int number = 1; number <= SeededStationCount; number++)
        {
            context.PumpStations.Add(new PumpStation
            {
                Name = $"Station {(char)('A' + number - 1)}",
                CapacityLps = 120 * number,
                Status = "In service",
                SHAPE = PointAt(4.80 + number * 0.02, 45.72),
                CreatedAt = installed,
            });
        }
    }

    private static string? ProbeServer()
    {
        try
        {
            var builder = new SqlConnectionStringBuilder(ServerConnectionString) { ConnectTimeout = 15 };

            using var connection = new SqlConnection(builder.ConnectionString);

            connection.Open();

            return null;
        }
        catch (Exception ex)
        {
            return $"SQL Server not reachable ({ex.GetType().Name}); install SQL Server LocalDB or set {EnvironmentVariable}.";
        }
    }
}
