using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
namespace skininjector_v2
{
    public class Injector
    {

        public static Action<int>? OnProgress;
        public static Action<string>? OnError;
        public static Func<string, Task<bool>>? OnConfirm;
        
        public static async Task ExecuteInjectionAsync(string sourcePath, string targetPath, bool usingEncrypt = true)
        {
            bool isTargetZip = File.Exists(targetPath) && Utils.IsZipFile(targetPath);
            bool isSourceZip = File.Exists(sourcePath) && Utils.IsZipFile(sourcePath);

            var sourcePackInfo = PackUtils.ReadPackData(sourcePath);
            var targetPackInfo = PackUtils.ReadPackData(targetPath);

            string workDir = Path.Combine(Path.GetTempPath(), "skininjector_" + Guid.NewGuid().ToString("N"));
            string preparedPath = Path.Combine(workDir, "skinpack");
            string? tempSource = null, tempTarget = null, targetZipBackup = null;
            string stage = "準備";
            
            string? wrapper = null;
            string? extractSource = null, extractTarget = null; // 掃除用(外側)s
            
            bool succeeded = false;
            
            try
            {
                Directory.CreateDirectory(workDir);

                string workingSource = sourcePath;
                string workingTarget = targetPath;
                
                if (isSourceZip)
                {
                    tempSource = Utils.ExtractZipToTempFolder(sourcePath, out extractSource)
                                 ?? throw new Exception("置き換え元のスキンパック(zip)の展開に失敗しました。");
                    workingSource = PackUtils.FindPackRootDir(tempSource)
                                    ?? throw new Exception("置き換え元のzipにmanifest.jsonが見つかりません。");
                }
                if (isTargetZip)
                {
                    tempTarget = Utils.ExtractZipToTempFolder(targetPath, out extractTarget)
                                 ?? throw new Exception("対象のスキンパック(zip)の展開に失敗しました。");
                    workingTarget = PackUtils.FindPackRootDir(tempTarget)
                                    ?? throw new Exception("対象のzipにmanifest.jsonが見つかりません。");
                    
                    var rel = Path.GetRelativePath(extractTarget!, workingTarget);
                    wrapper = rel == "." ? null : rel.Replace('\\', '/');
                    
                    targetZipBackup = Path.Combine(workDir, "backup.zip");
                    File.Copy(targetPath, targetZipBackup, true);
                }

                stage = "検証";
                var (isValid, error) = await TryValidateSkinPackAsync(workingSource, !usingEncrypt);
                if (!isValid) throw new Exception($"スキンパックの内容の一部が無効です。詳細:{error}");
                OnProgress?.Invoke(10);

                stage = "コピー";
                await CopyToTempFolder(workingSource, workingTarget, preparedPath); // ← 第3引数を追加
                OnProgress?.Invoke(30);

                if (usingEncrypt)
                { 
                    stage = "暗号化";
                    await Task.Run(() => EncryptSkinPack(preparedPath));
                }
                OnProgress?.Invoke(80);
                stage = "入れ替え";
                if (isTargetZip)
                {
                    try
                    {
                        Utils.CompressFolderToZipFile(preparedPath, targetPath, wrapper);
                    }
                    catch
                    {
                        // 壊れた可能性があるのでバックアップから戻す
                        if (targetZipBackup != null && File.Exists(targetZipBackup)) File.Copy(targetZipBackup, targetPath, true);
                        throw;
                    }   
                }
                else
                {
                    SwapSkinPack(preparedPath, targetPath);
                }
                OnProgress?.Invoke(100);
                succeeded = true;
            Logger.Info("Skin pack injection completed successfully.");
            HistoryManager.Add(new HistoryItem
            {
                Message = $"{targetPackInfo?.PackName} を {sourcePackInfo?.PackName} へ正常に置き換えました。",
                Status = "success",
                SourcePack = sourcePackInfo,
                TargetPack = targetPackInfo,
                Encrypted = usingEncrypt
            });
            }
            catch (Exception ex)
            {
                string msg = $"スキンパックの{stage}に失敗しました。詳細:{ex.Message}";
                HistoryManager.Add(new HistoryItem
                {
                    Message = $"{targetPackInfo?.PackName} から {sourcePackInfo?.PackName} への置き換えに失敗しました。",
                    Error = msg,
                    Status = "failed",
                    SourcePack = sourcePackInfo,
                    TargetPack = targetPackInfo,
                    Encrypted = usingEncrypt
                });
                Logger.Error(msg);
                throw; // 元の例外とスタックトレースを保つ
            }
            finally
            {
                TryDeleteDir(workDir);
                TryDeleteDir(extractTarget);
                TryDeleteDir(extractSource);
                if (succeeded && targetZipBackup != null)
                    try { File.Delete(targetZipBackup); } catch { }
            }
        }

        private static void TryDeleteDir(string? path)
        {
            if (path == null) return;
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        private static async Task CopyToTempFolder(string sourcePath, string targetPath, string tempPath)
        {
            Directory.CreateDirectory(tempPath);

            foreach (var dir in Directory.GetDirectories(sourcePath, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(Path.Combine(tempPath, Path.GetRelativePath(sourcePath, dir)));
                await Task.Yield();
            }
            foreach (var file in Directory.GetFiles(sourcePath, "*", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "manifest.json") continue;
                File.Copy(file, Path.Combine(tempPath, Path.GetRelativePath(sourcePath, file)), true);
                await Task.Yield();
            }
            Logger.Info($"Copied skin pack to temporary folder: {tempPath}");

            string targetDirectoryManifestPath = Path.Combine(targetPath, "manifest.json");
            if (File.Exists(targetDirectoryManifestPath))
            {
                File.Copy(targetDirectoryManifestPath, Path.Combine(tempPath, "manifest.json"), true);
                await Task.Yield();
                Logger.Info("Copied existing manifest.json to temporary folder.");
            }
            else
            {
                Logger.Error("No existing manifest.json found in target directory.");
                throw new Exception("No existing manifest json found in target directory.");
            }
            
            string languageDir = Path.Combine(sourcePath, "texts");
            string targetDirectoryLanguagePath = Path.Combine(targetPath, "texts/en_US.lang");

            Logger.Info($"Looking for language file at: {targetDirectoryLanguagePath}");

            if (Directory.Exists(languageDir) && File.Exists(targetDirectoryLanguagePath))
            {
                var targetLines = await File.ReadAllLinesAsync(targetDirectoryLanguagePath);
                string? skinpackName = null;

                foreach (var line in targetLines)
                {
                    if (line.StartsWith("skinpack.") && !line.Contains(".by="))
                    {
                        var parts = line.Split('=', 2);
                        if (parts.Length == 2)
                        {
                            skinpackName = parts[1];
                            break;
                        }
                    }
                }

                string tempLanguageDir = Path.Combine(tempPath, "texts");

                if (skinpackName == null)
                {
                    throw new Exception("skinpack name not found in target lang");
                }
                var skinpackLineRegex = new Regex(@"^skinpack\.(?!.*\.by=)[^=]+=.+");

                foreach (var langFile in Directory.GetFiles(tempLanguageDir, "*.lang"))
                {
                    var lines = await File.ReadAllLinesAsync(langFile);
                    var updated = lines.Select(line =>
                    {
                        if (skinpackLineRegex.IsMatch(line))
                        {
                            var key = line.Split('=', 2)[0];
                            return $"{key}={skinpackName}";
                        }
                        return line;
                    }).ToArray(); ;
                    await File.WriteAllLinesAsync(langFile, updated);
                }
            }
            else
            {
                Logger.Warn("No existing en_US.lang found in target directory.");
            }
        }

        private static void EncryptSkinPack(string tempPath)
        {
            Process encrypt = new();
            string currentDir = AppDomain.CurrentDomain.BaseDirectory;
            encrypt.StartInfo.FileName = Path.Combine(currentDir, "MCEnc", "McEncryptor.exe");
            if (!File.Exists(Path.Combine(currentDir, "MCEnc", "McEncryptor.exe")))
            {
                Logger.Error("McEncryptor.exe not found.");
                throw new FileNotFoundException("McEncryptor.exe not found.");
            }
            encrypt.StartInfo.UseShellExecute = false;
            encrypt.StartInfo.RedirectStandardInput = true;
            encrypt.StartInfo.CreateNoWindow = true;

            encrypt.Start();
            encrypt.StandardInput.WriteLine(tempPath);
            encrypt.StandardInput.Close();

            encrypt.WaitForExit();
        }
        
        private const string BackupMarker = "_old_";

        private static void SwapSkinPack(string preparedPath, string targetPath)
        {
            string backupPath = targetPath + BackupMarker + Guid.NewGuid().ToString("N");
            bool backedUp = false;

            if (Directory.Exists(targetPath))
            {
                Directory.Move(targetPath, backupPath); // 同じ親フォルダ内なので瞬時
                backedUp = true;
            }

            try
            {
                try { Directory.Move(preparedPath, targetPath); }
                catch (IOException) { CopyDirectory(preparedPath, targetPath); } // 別ドライブ(temp)の場合
            }
            catch
            {
                // 失敗したら元に戻す
                try { if (Directory.Exists(targetPath)) Directory.Delete(targetPath, true); } catch { }
                if (backedUp) { try { Directory.Move(backupPath, targetPath); } catch { } }
                throw;
            }

            // 成功したのでバックアップを消す(掴まれていたら少し待って再試行)
            for (int i = 0; i < 5; i++)
            {
                try { Directory.Delete(backupPath, true); return; }
                catch { Thread.Sleep(200); }
            }
            Logger.Warn($"Could not delete backup: {backupPath}"); // 残っても次回の掃除で消える
        }
        private static void CopyDirectory(string sourceDir, string destDir)
        {
            if (!Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string destFile = Path.Combine(destDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                string destSubDir = Path.Combine(destDir, Path.GetFileName(dir));
                CopyDirectory(dir, destSubDir);
            }
        }

        private static async Task<(bool isValid, string error)> TryValidateSkinPackAsync(string packPath, bool isEncrypted)
        {
            if (!Directory.Exists(packPath)) return Fail("Pack directory does not exist.");

            string manifestPath = Path.Combine(packPath, "manifest.json");
            string skinsJsonPath = Path.Combine(packPath, "skins.json");

            if (!File.Exists(manifestPath)) return Fail("manifest.json does not exist.");
            if (!IsJsonValid(manifestPath)) return Fail("manifest.json is invalid.");
            if (!File.Exists(skinsJsonPath)) return Fail("skins.json does not exist.");

            if (isEncrypted) return (true, ""); // 暗号化済みは中身を読めない

            if (!IsJsonValid(skinsJsonPath)) return Fail("skins.json is invalid.");
            if (!await IsSkinValidAsync(skinsJsonPath)) return Fail("skins.json content is invalid.");

            return (true, "");

            static (bool, string) Fail(string msg) { Logger.Error(msg); return (false, msg); }
        }

        private static bool IsJsonValid(string jsonPath)
        {
            try
            {
                using var _ = JsonDocument.Parse(File.ReadAllText(jsonPath));
                return true;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                return false;
            }
        }

        private static async Task<bool> IsSkinValidAsync(string skinsJsonPath)
        {
            if (!File.Exists(skinsJsonPath))
                throw new Exception("Skins Json does not exists.");

            string jsonContent = File.ReadAllText(skinsJsonPath);
            string baseDir = Path.GetDirectoryName(skinsJsonPath)!;

            var validCount = 0;
            var warnings = new List<string>();

            try
            {
                var data = JsonSerializer.Deserialize<Root>(jsonContent);

                if (data?.Skins is null || data.Skins.Length == 0)
                {
                    Logger.Error("skins array is missing or empty.");
                    return false;
                }

                for (int i = 0; i < data.Skins.Length; i++)
                {
                    var s = data.Skins[i];

                    if (string.IsNullOrWhiteSpace(s.LocalizationName) ||
                        string.IsNullOrWhiteSpace(s.Geometry) ||
                        string.IsNullOrWhiteSpace(s.Texture) ||
                        string.IsNullOrWhiteSpace(s.Type))
                    {
                        var msg = $"Skin[{i}] missing required fields.";
                        Logger.Warn(msg);
                        warnings.Add(msg);
                        continue;
                    }

                    // texture
                    string texturePath = Path.Combine(baseDir, s.Texture);
                    if (!File.Exists(texturePath))
                    {
                        var msg = $"Skin{i} texture not found: {s.Texture}";
                        Logger.Warn(msg);
                        warnings.Add(msg);
                        continue;
                    }

                    // cape（任意）
                    if (!string.IsNullOrWhiteSpace(s.Cape))
                    {
                        string capePath = Path.Combine(baseDir, s.Cape);
                        if (!File.Exists(capePath))
                        {
                            var msg = $"Skin[{i}] cape not found: {s.Cape}";
                            Logger.Warn(msg);
                            warnings.Add(msg);
                            continue;
                        }
                    }

                    validCount++;
                }

                if (validCount <= 0)
                {
                    Logger.Error("No valid skins found in skins.json.");
                    return false;
                }

                Logger.Info($"Total valid skins found: {validCount}");
                Logger.Info($"Total skins processed: {data.Skins.Length}");
                Logger.Info("skins.json content is valid.");

                // 警告がある場合はダイアログで続けるかを選択
                if (warnings.Count > 0 && OnConfirm != null)
                {
                    var warningMessage = $"スキンが正常に読み込まれない可能性があります。\n\n{string.Join("\n", warnings)}\n\n{data.Skins.Length}個のスキンのうち{data.Skins.Length-validCount}個がチェックに失敗しました。\n\n続行しますか？";
                    var shouldContinue = await OnConfirm(warningMessage);
                    if (!shouldContinue)
                    {
                        Logger.Info("User cancelled injection due to warnings.");
                        return false;
                    }
                }

                return true;
            }
            catch (JsonException ex)
            {
                Logger.Error($"Invalid JSON format: {ex.Message}");
                return false;
            }
        }

    }

    record Root(
        [property: JsonPropertyName("skins")]
    Skin[] Skins
);

    record Skin(
        [property: JsonPropertyName("localization_name")]
    string LocalizationName,

        [property: JsonPropertyName("geometry")]
    string Geometry,

        [property: JsonPropertyName("texture")]
    string Texture,

        [property: JsonPropertyName("type")]
    string Type,

        [property: JsonPropertyName("cape")]
    string? Cape
    );
}
