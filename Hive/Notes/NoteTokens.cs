using System;
using Microsoft.ML.Tokenizers;

namespace Hive.Notes;

public static class NoteTokens
{
    private static readonly Lazy<Tokenizer> Tokenizer = new(() => TiktokenTokenizer.CreateForEncoding("cl100k_base"));
    private static readonly object Gate = new();

    public static int Count(string content)
    {
        if (string.IsNullOrEmpty(content)) return 0;
        lock (Gate) return Tokenizer.Value.CountTokens(content);
    }
}
