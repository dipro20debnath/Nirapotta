using Nirapotta.Service;

// Run by the setup program's uninstaller (as administrator) just before it deletes the data on
// purpose, so that a reinstall's fresh database is not reported as tampering (decision 024).
if (args is ["--reset-mark"])
{
    return LogIntegrity.WriteResetMark() ? 0 : 1;
}

// Runs as a LocalSystem Windows service in production (it needs to read the
// Security event log), and as a plain console app when started from a terminal.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = Worker.ServiceName);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
return 0;
