using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hive.Mcp;

public static class McpConnectionSettings
{
    public static string Create(string configPath, int format, int timeoutSeconds = 30)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Hive's executable path is unavailable.");
        var arguments = new List<string>();
        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var assembly = Assembly.GetEntryAssembly()?.Location;
            if (string.IsNullOrEmpty(assembly)) throw new InvalidOperationException("Hive's assembly path is unavailable.");
            arguments.Add(assembly);
        }
        arguments.AddRange(["--mcp", "--config", configPath]);

        var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
        if (format == 1)
            return JsonSerializer.Serialize(new { servers = new { hive = new { type = "stdio", command = executable, args = arguments } } }, jsonOptions);
        if (format == 2)
        {
            var tomlStrings = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            return $"[mcp_servers.hive]\ncommand = {JsonSerializer.Serialize(executable, tomlStrings)}\nargs = {JsonSerializer.Serialize(arguments, tomlStrings)}\n";
        }
        if (format == 3)
            return JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["$schema"] = "https://opencode.ai/config.json",
                ["mcp"] = new
                {
                    servers = new
                    {
                        hive = new
                        {
                            type = "local",
                            command = new[] { executable }.Concat(arguments).ToArray(),
                            codemode = false,
                            timeout = new { execution = Math.Clamp(timeoutSeconds, 1, 600) * 1000 }
                        }
                    }
                }
            }, jsonOptions);
        return JsonSerializer.Serialize(new { mcpServers = new { hive = new { command = executable, args = arguments } } }, jsonOptions);
    }
}
