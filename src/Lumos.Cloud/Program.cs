using Lumos.Cloud;

try
{
    if (args.Length != 0) throw new InvalidOperationException();
    var credentials = LocalCredentials.Load(Environment.GetEnvironmentVariable);
    var portText = Environment.GetEnvironmentVariable("LUMOS_PORT") ?? "5140";
    if (!int.TryParse(portText, out var port) || port is < 1 or > 65535) throw new InvalidOperationException();
    await using var app = CloudApplication.Build(credentials, port);
    await app.RunAsync();
    return 0;
}
catch (Exception)
{
    // Never print exception/configuration objects, which may contain external values.
    Console.Error.WriteLine("Cloud startup failed. Check local credentials and loopback port availability.");
    return 2;
}
