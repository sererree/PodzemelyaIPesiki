using System.Net;
using System.Net.Sockets;
using PodzemelyaIPesiki.Server;

// Запуск: dotnet run -- [--port 5050] [--players 4]
int Option(string name, int fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var value) ? value : fallback;
}

var port = Option("--port", 5050);
var players = Math.Clamp(Option("--players", 4), 2, 4);

var server = new GameServer(port, players);
server.Start();

Console.WriteLine($"Сервер «Подземелья и пёсики»: порт {port}, игроков: {players}");
foreach (var address in Dns.GetHostAddresses(Dns.GetHostName()).Where(a => a.AddressFamily == AddressFamily.InterNetwork))
    Console.WriteLine($"  адрес для клиентов: {address}");
Console.WriteLine("Остановить: Ctrl+C");

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
await server.RunAsync(stop.Token);
