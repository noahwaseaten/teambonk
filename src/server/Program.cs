using TeamBonk.Common.Net;

// Usage: TeamBonk.Server [port]   (or the PORT environment variable). One UDP port, nothing else.
var portText = args.FirstOrDefault() ?? Environment.GetEnvironmentVariable("PORT") ?? "";
var port = int.TryParse(portText, out var parsed) ? parsed : RelayServer.DefaultPort;

void Log(string line) => Console.WriteLine($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z {line}");

using var server = new RelayServer(Log);
if (!server.Start(port))
{
    Log($"could not listen on UDP {port}; is another copy running?");
    return 1;
}

Log($"TeamBonk server listening on UDP {port}");

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => stop.Cancel();

// Windows rounds every sleep up to about 15 ms, which each relayed packet would wait out twice per round trip.
if (OperatingSystem.IsWindows())
{
    _ = TimeBeginPeriod(1);
}

var nextReport = DateTime.UtcNow.AddMinutes(10);
while (!stop.IsCancellationRequested)
{
    server.Poll();
    Thread.Sleep(2);

    if (DateTime.UtcNow >= nextReport)
    {
        nextReport = DateTime.UtcNow.AddMinutes(10);
        Log($"{server.RoomCount} room(s), {server.RelayedBytes / 1024 / 1024} MB relayed so far");
    }
}

Log("stopped");
return 0;

[System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
static extern uint TimeBeginPeriod(uint milliseconds);
