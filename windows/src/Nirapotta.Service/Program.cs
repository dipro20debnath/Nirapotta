using Nirapotta.Service;

// Runs as a LocalSystem Windows service in production (it needs to read the
// Security event log), and as a plain console app when started from a terminal.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = Worker.ServiceName);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
