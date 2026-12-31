using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using RdpBridge.Mcp;

// Silence host startup/shutdown logs so they don't corrupt the MCP stdio stream
var builder = Host.CreateApplicationBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Warning);

builder.Services
    .AddSingleton<PipeClient>()
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<RdpBridgeTools>();

await builder.Build().RunAsync();
