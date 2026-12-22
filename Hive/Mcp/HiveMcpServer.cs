using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Hive.Notes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Hive.Mcp;

public static class HiveMcpServer
{
    public static async Task<int> RunAsync(string[] args)
    {
        string? configPath = null;
        if (args.Length != 0)
        {
            if (args.Length != 2 || args[0] != "--config" || string.IsNullOrWhiteSpace(args[1]))
            {
                Console.Error.WriteLine("Usage: Hive --mcp [--config <config.json>]");
                return 2;
            }
            configPath = args[1];
        }

        try
        {
            var builder = Host.CreateEmptyApplicationBuilder(settings: null);
            builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Services.AddSingleton(new WorkspaceConfigStore(configPath));
            builder.Services.AddSingleton<HiveMcpTools>();
            builder.Services.AddMcpServer()
                .WithStdioServerTransport()
                .WithTools<HiveMcpTools>();
            using var host = builder.Build();
            await host.RunAsync();
            return 0;
        }
        catch (Exception exception)
        {
            HiveLog.Error("Starting the MCP server", exception);
            Console.Error.WriteLine($"Hive MCP could not start: {exception.Message}");
            return 1;
        }
    }
}

[McpServerToolType]
public sealed class HiveMcpTools(WorkspaceConfigStore configStore)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [McpServerTool(Name = "hive_read", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List notes in the current Hive workspace, or read one note by its exact title.")]
    public Task<string> Read(
        [Description("Optional note title. Omit to list notes and their dates.")] string? title = null,
        CancellationToken cancellationToken = default) =>
        WithWorkspace(async (store, config, token) =>
        {
            var notes = store.LoadHeaders(token);
            token.ThrowIfCancellationRequested();
            if (title is null)
                return JsonSerializer.Serialize(new
                {
                    notes = notes.Select(note => new { note.Title, note.CreatedAtUtc, note.EditedAtUtc, author = AuthorName(note.Author) })
                }, JsonOptions);

            if (string.IsNullOrWhiteSpace(title)) throw new McpException("Provide a note title or omit it to list notes.");
            var matches = notes.Where(note => string.Equals(note.Title, title, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0) throw new McpException($"No note titled '{title}' was found.");
            if (matches.Count > 1) throw new McpException("More than one note has that title. Use a unique title in Hive.");
            var match = matches[0];
            var content = await ReadLimitedContentAsync(match.FilePath,
                Math.Clamp(config.McpMaximumResponseKiB, 1, 10240) * 1024, token);
            var tokens = await Task.Run(() => NoteTokens.Count(content), token).WaitAsync(token);
            return JsonSerializer.Serialize(new
            {
                match.Title, content, match.CreatedAtUtc, match.EditedAtUtc,
                author = AuthorName(match.Author), tokenCount = tokens, tokenizer = "cl100k_base"
            }, JsonOptions);
        }, cancellationToken);

    [McpServerTool(Name = "hive_publish", Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a new Markdown note in the current Hive workspace. Existing notes are never overwritten; duplicate titles receive a number.")]
    public Task<string> Publish(
        [Description("The title for the new note.")] string title,
        [Description("The Markdown content of the new note.")] string content,
        CancellationToken cancellationToken = default) =>
        WithWorkspace(async (store, _, token) =>
        {
            if (string.IsNullOrWhiteSpace(title)) throw new McpException("A note title is required.");
            var note = await store.CreateAsync(title, content ?? "", NoteAuthor.AiAgent, token);
            return JsonSerializer.Serialize(new { action = "created", note.Title, note.CreatedAtUtc, note.EditedAtUtc, author = "aiAgent" }, JsonOptions);
        }, cancellationToken);

    private static string AuthorName(NoteAuthor author) => author switch
    {
        NoteAuthor.User => "user",
        NoteAuthor.AiAgent => "aiAgent",
        _ => "unknown"
    };

    private static McpException ResponseTooLarge() =>
        new("The response exceeds Hive's maximum response size. Read a single note or increase the limit in Hive settings.");

    private static async Task<string> ReadLimitedContentAsync(string path, int maximumBytes, CancellationToken token)
    {
        using var reader = File.OpenText(path);
        var content = new StringBuilder();
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (content.Length + read > maximumBytes) throw ResponseTooLarge();
            content.Append(buffer, 0, read);
        }
        var result = content.ToString();
        if (Encoding.UTF8.GetByteCount(result) > maximumBytes) throw ResponseTooLarge();
        return result;
    }

    private async Task<string> WithWorkspace(
        Func<NotesStore, WorkspaceConfig, CancellationToken, Task<string>> action, CancellationToken cancellationToken)
    {
        try
        {
            var config = configStore.Load();
            var path = config.WorkspacePath;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                throw new McpException("Choose an existing workspace in Hive before using these tools.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(config.McpRequestTimeoutSeconds, 1, 600)));
            var result = await action(new NotesStore(path), config, timeout.Token);
            if (Encoding.UTF8.GetByteCount(result) > Math.Clamp(config.McpMaximumResponseKiB, 1, 10240) * 1024)
                throw ResponseTooLarge();
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new McpException("The Hive request timed out. Increase the request timeout in Hive settings.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            HiveLog.Error("Accessing the MCP workspace", exception);
            throw new McpException("Hive could not access the workspace or its configuration. Check the workspace in the app.", exception);
        }
    }
}
