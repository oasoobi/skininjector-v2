using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace skininjector_v2;

public class PackUtils
{
    private static readonly Regex SkinPackNameRegex = new(@"^skinpack\.[^=\s]+=(.*\S.*)$", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly string[] LangFiles = { "texts/ja_JP.lang", "texts/en_US.lang" };

    private static string? FindLocalizedNameCore(Func<string, string?> readText)
    {
        foreach (var lang in LangFiles)
        {
            var text = readText(lang);
            if (text == null) continue;

            var m = SkinPackNameRegex.Match(text);
            if (m.Success) return m.Groups[1].Value.Trim();
        }
        return null;
    }
    
    private static string? FindPackRootInZip(ZipArchive zip)
    {
        string? bestPrefix = null;
        int bestDepth = int.MaxValue;

        foreach (var e in zip.Entries)
        {
            string name = e.FullName.Replace('\\', '/');
            if (name.StartsWith("__MACOSX/")) continue; // macOSのゴミ

            if (name != "manifest.json" && !name.EndsWith("/manifest.json")) continue;

            int depth = name.Count(c => c == '/');
            if (depth < bestDepth)
            {
                bestDepth = depth;
                bestPrefix = name[..^"manifest.json".Length];
            }
        }
        return bestPrefix;
    }
    
    public static string? FindPackRootDir(string dir)
    {
        if (File.Exists(Path.Combine(dir, "manifest.json"))) return dir;

        return Directory.EnumerateFiles(dir, "manifest.json", SearchOption.AllDirectories)
            .Where(p => !p.Contains("__MACOSX"))
            .OrderBy(p => p.Count(c => c == Path.DirectorySeparatorChar))
            .Select(Path.GetDirectoryName)
            .FirstOrDefault();
    }

    private static string? FindLocalizedNameFromZip(ZipArchive zip, string prefix)
        => FindLocalizedNameCore(lang => ReadEntryText(zip, prefix + lang));

    private static string? FindLocalizedNameFromDirectory(string dirPath)
        => FindLocalizedNameCore(lang =>
        {
            var path = Path.Combine(dirPath, lang.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? File.ReadAllText(path) : null;
        });

    private static string? ReadEntryText(ZipArchive zip, string entryName)
    {
        var entry = zip.GetEntry(entryName);
        if (entry == null) return null;
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static PackData? ReadPackData(string path)
    {
        try
        {
            if (Directory.Exists(path)) return ReadPackDataFromDirectory(path);
            if (File.Exists(path)) return ReadPackDataFromZip(path);

            Logger.Info($"Path not found: {path}");
            return null;
        }
        catch (InvalidDataException)
        {
            Logger.Info($"Skipping non-zip file: {path}");
            return null;
        }
        catch (Exception ex)
        {
            Logger.Error($"{path} is invalid: {ex.Message}");
            return null; // 1個壊れていても他は読み込む
        }
    }
    
    private static PackData? ReadPackDataFromZip(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

        string? prefix = FindPackRootInZip(zip);
        if (prefix == null) return null;

        string? content = ReadEntryText(zip, prefix + "manifest.json");
        if (content == null) return null;

        return BuildPackData(content, filePath, FindLocalizedNameFromZip(zip, prefix));
    }

    private static PackData? ReadPackDataFromDirectory(string dirPath)
    {
        string manifestPath = Path.Combine(dirPath, "manifest.json");
        if (!File.Exists(manifestPath)) return null;

        string content = File.ReadAllText(manifestPath);
        return BuildPackData(content, dirPath, FindLocalizedNameFromDirectory(dirPath));
    }

    private static PackData BuildPackData(string manifestJson, string path, string? localizedName)
    {
        var json = JsonNode.Parse(manifestJson);
        string? packUuid = json?["header"]?["uuid"]?.GetValue<string>();

        // ローカライズ名 → manifestのname → "Unknown"
        string? packName = !string.IsNullOrEmpty(localizedName)
            ? localizedName
            : json?["header"]?["name"]?.GetValue<string>();

        return new PackData
        {
            FolderPath = path,
            PackName = string.IsNullOrEmpty(packName) ? "Unknown" : packName,
            PackUuid = packUuid
        };
    }
    
    public static List<PackData> ReadAllPacks(string targetPath)
    {
        return Directory.EnumerateFileSystemEntries(targetPath) // ファイルもフォルダも対象
            .AsParallel()
            .AsOrdered()
            .Select(ReadPackData)
            .Where(p => p != null)
            .Select(p => p!)
            .ToList();
    }
}