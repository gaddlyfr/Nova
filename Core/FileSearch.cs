using System.Data.OleDb;
using System.IO;

namespace Nova.Core;

/// <summary>Searches the user's files through the Windows Search index (instant, no crawling).</summary>
public static class FileSearch
{
    private const string ConnectionString = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";

    public static Task<List<string>> SearchAsync(string term, int max, CancellationToken ct) => Task.Run(() =>
    {
        var results = new List<string>();
        term = term.Trim();
        if (term.Length < 2) return results;

        var escaped = term.Replace("'", "''").Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
        var scope = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/');
        var exclusions = string.Concat(NoisyFolders.Select(f => $"AND NOT System.ItemUrl LIKE '%/{f}/%' "));
        var sql =
            // System.ItemUrl holds the real path ("file:C:/Users/..."); ItemPathDisplay is localized ("C:\Użytkownicy\...").
            $"SELECT TOP {max * 5} System.ItemUrl, System.FileName FROM SystemIndex " +
            $"WHERE SCOPE='file:{scope.Replace("'", "''")}' " +
            $"AND System.FileName LIKE '%{escaped}%' " +
            exclusions +
            "ORDER BY System.DateModified DESC";

        try
        {
            using var conn = new OleDbConnection(ConnectionString);
            conn.Open();
            ct.ThrowIfCancellationRequested();
            using var cmd = new OleDbCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (reader[0] is not string url || !url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue;
                var p = url[5..].Replace('/', '\\');
                if (File.Exists(p) || Directory.Exists(p))
                    results.Add(p);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { Log.Write("File search failed: " + ex.Message); }

        // Names starting with the term first, then by word start, then the rest (newest first within groups).
        var nterm = Text.Norm(term);
        return results
            .Select((p, i) => (p, i, rank: Rank(Text.Norm(Path.GetFileName(p)), nterm)))
            .OrderBy(x => x.rank).ThenBy(x => x.i)
            .Take(max).Select(x => x.p).ToList();
    }, ct);

    private static readonly string[] NoisyFolders =
    [
        "AppData", "node_modules", ".git", ".gradle", ".idea", ".vs", "__pycache__", ".venv", "venv",
        "Library/PackageCache", "Library/Artifacts", "obj", "bin", "build", "dist", "cachestr",
    ];

    private static int Rank(string name, string term) =>
        name.StartsWith(term, StringComparison.Ordinal) ? 0
        : name.Contains(" " + term) || name.Contains("-" + term) || name.Contains("_" + term) ? 1
        : 2;
}
