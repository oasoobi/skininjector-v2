using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using System.Collections.Concurrent;
using System.Text;


namespace skininjector_v2
{
    public static class Utils {
        public static bool IsZipFile(string filePath)
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Length < 4) return false;
                Span<byte> header = stackalloc byte[4];
                if (fs.Read(header) < 4) return false;
                return header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04;
            }
            catch
            {
                return false;
            }
        }

        public static string? ExtractZipToTempFolder(string zipPath, out string extractDir)
        {
            extractDir = Path.Combine(Path.GetTempPath(), "skininjector-v2", "packs", Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(extractDir);
                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string? root = PackUtils.FindPackRootDir(extractDir);
                if (root == null)
                {
                    Logger.Error($"manifest.json not found in extracted zip: {zipPath}");
                    try { Directory.Delete(extractDir, true); } catch { }
                    return null;
                }
                return root;
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to extract zip {zipPath}: {ex.Message}");
                try { if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true); } catch { }
                return null;
            }
        }

        public static void CompressFolderToZipFile(string folder, string zipPath, string? entryPrefix = null)
        {
            string tmp = zipPath + ".tmp_" + Guid.NewGuid().ToString("N");
            try
            {
                using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
                {
                    foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        string rel = Path.GetRelativePath(folder, file).Replace('\\', '/');
                        string entryName = string.IsNullOrEmpty(entryPrefix) ? rel : $"{entryPrefix.TrimEnd('/')}/{rel}";
                        zip.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
                    }
                }
                File.Move(tmp, zipPath, overwrite: true); // 書き込み失敗で元のzipを壊さない
            }
            finally
            {
                if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
            }
        }

        public static void CopyDirectory(string sourceDir, string destinationDir, IEnumerable<string>? excludeFileNames = null)
        {
            excludeFileNames ??= Enumerable.Empty<string>();

            if (!Directory.Exists(destinationDir))
            {
                Directory.CreateDirectory(destinationDir);
            }

            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string fileName = Path.GetFileName(file);

                if (excludeFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                File.Copy(file, Path.Combine(destinationDir, fileName), true);
            }

            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                string dirName = Path.GetFileName(subDir);
                CopyDirectory(subDir, Path.Combine(destinationDir, dirName), excludeFileNames);
            }
        }

        public static PackData? GetPackInfoFromManifest(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                return null;

            try
            {
                string content = File.ReadAllText(manifestPath);
                var json = JsonObject.Parse(content);

                if (json == null)
                    return null;

                string folderPath = Path.GetDirectoryName(manifestPath) ?? "";

                string? packName = json["header"]?["name"]?.GetValue<string>();
                string? packUuid = json["header"]?["uuid"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(packName))
                {
                    packName = "Unknown";
                }
                else
                {
                    packName = packName.Replace("\n", "").Replace("\r", "");

                    string textsFolder = Path.Combine(folderPath, "texts");

                    if (Directory.Exists(textsFolder))
                    {
                        Regex regex = new(@"^skinpack\.[^=\s]+=(.*\S.*)$", RegexOptions.Multiline);

                        string japaneseFilePath = Path.Combine(textsFolder, "ja_JP.lang");
                        string englishFilePath = Path.Combine(textsFolder, "en_US.lang");

                        string? langFile = null;

                        if (File.Exists(japaneseFilePath))
                            langFile = japaneseFilePath;
                        else if (File.Exists(englishFilePath))
                            langFile = englishFilePath;

                        if (langFile != null)
                        {
                            string text = File.ReadAllText(langFile);
                            Match match = regex.Match(text);

                            if (match.Success)
                                packName = match.Groups[1].Value.Trim();
                        }
                    }
                }

                return new PackData
                {
                    FolderPath = folderPath,
                    PackName = packName,
                    PackUuid = packUuid
                };
            }
            catch (Exception ex)
            {
                Logger.Error($"{manifestPath} is invalid: {ex.Message}");
                return null;
            }
        }
    }

}
