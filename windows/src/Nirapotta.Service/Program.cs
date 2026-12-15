using Nirapotta.Service;

// Run by the setup program's uninstaller (as administrator) just before it deletes the data on
// purpose, so that a reinstall's fresh database is not reported as tampering (decision 024).
if (args is ["--reset-mark"])
{
    return LogIntegrity.WriteResetMark() ? 0 : 1;
}

// The app's "Fix" button: started with Windows' administrator prompt, changes only what is listed.
if (args is ["--fix", var list])
{
    return Nirapotta.Core.Fixes.FixPlanner.Parse(list) is { } fixes ? SystemFixes.Run(fixes, Console.Out) : SystemFixes.BadArguments;
}

// "Stop and quarantine" with Administrator permission (decision 040): started by the app with
// Windows' Administrator prompt, only for a file the service itself flagged.
if (args is [var first, ..] && first.StartsWith(AdminRemoval.Prefix, StringComparison.Ordinal))
{
    return await AdminRemoval.RunAsync(args, Console.Out);
}

// What the device monitor sees (for bug reports and CI): one line per keyboard, USB drive and
// USB network adapter, with the identity it remembers.
if (args is ["--devices"])
{
    foreach (var d in DeviceMonitor.Snapshot())
    {
        Console.WriteLine($"{d.Kind,-9} {Nirapotta.Core.Devices.DeviceTracker.Identity(d)}  {d.Name}");
    }
    return 0;
}

// Runs as a LocalSystem Windows service in production (it needs to read the
// Security event log), and as a plain console app when started from a terminal.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = Worker.ServiceName);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
return 0;
