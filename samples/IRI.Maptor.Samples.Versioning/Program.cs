using IRI.Maptor.Samples.Versioning;

// Creates the sample database, starts the API and waits. Point any HTTP client (or a Maptor
// VersioningWebDataSource) at the printed address; send a user id in the X-Sample-User header.

if (SampleDatabase.UnavailableReason is { } reason)
{
    Console.WriteLine(reason);
    return 1;
}

const string databaseName = "maptor_versioning_sample";

Console.WriteLine($"Creating database '{databaseName}' ...");

var connectionString = await SampleDatabase.CreateAsync(databaseName);

await using var api = await SampleApi.StartAsync(connectionString, "http://127.0.0.1:5199");

Console.WriteLine($"API:        {api.BaseUrl}");
Console.WriteLine($"Pipes:      GET {api.ListUrl("WaterPipe")}   (under versioning)");
Console.WriteLine($"Stations:   GET {api.ListUrl("PumpStation")} (ordinary layer)");
Console.WriteLine($"Versioning: {api.BaseUrl}/Versioning/...");
Console.WriteLine();
Console.WriteLine($"Users ({SampleUsers.Header} header):");

foreach (var user in SampleUsers.All)
    Console.WriteLine($"  {user.Id,3}  {user.Name,-16} {user.Roles}");

Console.WriteLine();
Console.WriteLine("Press Enter to stop and drop the database.");
Console.ReadLine();

await api.DisposeAsync();
await SampleDatabase.DropAsync(databaseName);

return 0;
