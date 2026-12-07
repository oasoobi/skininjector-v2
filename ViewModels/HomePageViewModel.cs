using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace skininjector_v2.ViewModels
{
    public partial class HomePageViewModel : ObservableObject
    {
        private const string LegacyMinecraftPath = "%LocalAppData%\\Packages\\Microsoft.MinecraftUWP_8wekyb3d8bbwe\\LocalState\\premium_cache\\skin_packs";
        private const string LegacyMinecraftPreviewPath = "%LocalAppData%\\Packages\\Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe\\LocalState\\premium_cache\\skin_packs";
        private const string MinecraftPath = "%AppData%\\Minecraft Bedrock\\premium_cache\\skin_packs";
        private const string MinecraftPreviewPath = "%AppData%\\Minecraft Bedrock Preview\\premium_cache\\skin_packs";
        private static readonly string[] SupportedExtensions = { ".zip" };

        private string _minecraftTargetPath = "";
        private string _minecraftPreviewTargetPath = "";
        private string _targetPath = "";
        private bool _initialized;
        private readonly System.Collections.Generic.List<PackData> _allPacks = new();

        public ObservableCollection<PackData> FilteredPacks { get; } = new();

        public event Action<string, bool>? MessageRequested;

        private bool _minecraftExists;
        private bool _minecraftPreviewExists;
        private bool _isBusy;
        private int _progressValue;
        private string _selectedSkinPackPath = "";
        private string _currentTargetDisplayPath = "";
        private string _searchText = "";
        private bool _isEncrypted = true;
        private PackData? _selectedPack;
        private int _selectedEditionIndex = -1;

        public bool MinecraftExists
        {
            get => _minecraftExists;
            private set
            {
                if (SetProperty(ref _minecraftExists, value))
                    OnPropertyChanged(nameof(EditionChangedEnabled));
            }
        }

        public bool MinecraftPreviewExists
        {
            get => _minecraftPreviewExists;
            private set
            {
                if (SetProperty(ref _minecraftPreviewExists, value))
                    OnPropertyChanged(nameof(EditionChangedEnabled));
            }
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    OnPropertyChanged(nameof(IsUiEnabled));
                    OnPropertyChanged(nameof(CanRestore));
                }
            }
        }

        public int ProgressValue
        {
            get => _progressValue;
            set => SetProperty(ref _progressValue, value);
        }

        public string SelectedSkinPackPath
        {
            get => _selectedSkinPackPath;
            set => SetProperty(ref _selectedSkinPackPath, value);
        }

        public string CurrentTargetDisplayPath
        {
            get => _currentTargetDisplayPath;
            private set => SetProperty(ref _currentTargetDisplayPath, value);
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                    ApplyFilter();
            }
        }

        public bool IsEncrypted
        {
            get => _isEncrypted;
            set => SetProperty(ref _isEncrypted, value);
        }

        public PackData? SelectedPack
        {
            get => _selectedPack;
            set
            {
                if (SetProperty(ref _selectedPack, value))
                    OnPropertyChanged(nameof(CanRestore));
            }
        }

        public int SelectedEditionIndex
        {
            get => _selectedEditionIndex;
            set
            {
                if (SetProperty(ref _selectedEditionIndex, value))
                    UpdateSelectedEdition(value);
            }
        }

        public bool EditionChangedEnabled => MinecraftExists && MinecraftPreviewExists;
        public bool IsUiEnabled => !IsBusy;
        public bool CanRestore => SelectedPack != null && !IsBusy;

        public void Initialize()
        {
            if (!_initialized)
            {
                _initialized = true;
                _minecraftTargetPath = FindExistingPath(MinecraftPath, LegacyMinecraftPath);
                _minecraftPreviewTargetPath = FindExistingPath(MinecraftPreviewPath, LegacyMinecraftPreviewPath);
                MinecraftExists = _minecraftTargetPath.Length > 0;
                MinecraftPreviewExists = _minecraftPreviewTargetPath.Length > 0;

                if (!MinecraftExists && !MinecraftPreviewExists)
                {
                    Logger.Error("Minecraft skin pack path not found.");
                    RequestMessage("Minecraftが見つかりませんでした。インストールされているかを確認してください。", false);
                    return;
                }

                SelectedEditionIndex = MinecraftExists ? 0 : 1;
            }

            RefreshPacks();
        }

        public void SetSelectedSkinPackPath(string path)
        {
            SelectedSkinPackPath = path;
        }

        [RelayCommand]
        private void ReloadPacks()
        {
            RefreshPacks();
        }

        [RelayCommand]
        private async Task InjectAsync()
        {
            string sourcePath = SelectedSkinPackPath.Trim();
            if (!IsSupportedSource(sourcePath))
            {
                RequestMessage("置き換え元のスキンパックが選択されていません。", false);
                return;
            }

            if (SelectedPack?.FolderPath is not string targetPath)
            {
                RequestMessage("置き換え先のスキンパックが選択されていません。", false);
                return;
            }

            if (!PathExists(sourcePath))
            {
                RequestMessage("置き換え元のスキンパックのパスが存在しません。", false);
                return;
            }

            if (!PathExists(targetPath))
            {
                RequestMessage("置き換え先のスキンパックのパスが存在しません。", false);
                return;
            }

            try
            {
                IsBusy = true;
                ProgressValue = 0;
                Injector.OnProgress += UpdateProgress;
                await Injector.ExecuteInjectionAsync(sourcePath, targetPath, IsEncrypted);
                RequestMessage("処理が正常に終了しました。", true);
            }
            catch (Exception ex)
            {
                RequestMessage($"エラーが発生しました: {ex.Message}", false);
            }
            finally
            {
                Injector.OnProgress -= UpdateProgress;
                IsBusy = false;
                SelectedPack = null;
                RefreshPacks();
            }
        }

        [RelayCommand]
        private void DeleteSkinData()
        {
            if (SelectedPack?.FolderPath is not string targetPath)
            {
                RequestMessage("復元するスキンパックが選択されていません。", false);
                return;
            }

            try
            {
                if (File.Exists(targetPath))
                    File.Delete(targetPath);
                else if (Directory.Exists(targetPath))
                    Directory.Delete(targetPath, true);
                else
                {
                    RequestMessage("復元するスキンパックのパスが存在しません。", false);
                    return;
                }

                ProgressValue = 100;
                SelectedPack = null;
                RefreshPacks();
                RequestMessage("スキンデータを復元する準備ができました。マイクラの更衣室でスキンパックを再読み込みすることで復元されます。(復元するまでSkinInjector上には表示されません。)", true);
            }
            catch (Exception ex)
            {
                RequestMessage($"スキンデータを削除できませんでした: {ex.Message}", false);
            }
        }

        private void UpdateSelectedEdition(int value)
        {
            _targetPath = value switch
            {
                0 when MinecraftExists => _minecraftTargetPath,
                1 when MinecraftPreviewExists => _minecraftPreviewTargetPath,
                _ => ""
            };

            CurrentTargetDisplayPath = value switch
            {
                0 when MinecraftExists => Environment.ExpandEnvironmentVariables(MinecraftPath),
                1 when MinecraftPreviewExists => Environment.ExpandEnvironmentVariables(MinecraftPreviewPath),
                _ => ""
            };
            SelectedPack = null;
            RefreshPacks();
        }

        private void RefreshPacks()
        {
            try
            {
                _allPacks.Clear();
                if (!string.IsNullOrEmpty(_targetPath) && Directory.Exists(_targetPath))
                    _allPacks.AddRange(PackUtils.ReadAllPacks(_targetPath));

                SearchText = "";
                SelectedPack = null;
                ApplyFilter();
            }
            catch (Exception ex)
            {
                RequestMessage($"スキンパック一覧を読み込めませんでした: {ex.Message}", false);
            }
        }

        private void ApplyFilter()
        {
            var search = SearchText.Trim();
            var filtered = string.IsNullOrEmpty(search)
                ? _allPacks
                : Guid.TryParse(search, out var guid)
                    ? _allPacks.Where(pack => string.Equals(pack.PackUuid, guid.ToString(), StringComparison.OrdinalIgnoreCase)).ToList()
                    : _allPacks.Where(pack => pack.PackName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true).ToList();

            FilteredPacks.Clear();
            foreach (var pack in filtered)
                FilteredPacks.Add(pack);
        }

        private static string FindExistingPath(string currentPath, string legacyPath)
        {
            string expanded = Environment.ExpandEnvironmentVariables(currentPath);
            if (Directory.Exists(expanded))
                return expanded;

            expanded = Environment.ExpandEnvironmentVariables(legacyPath);
            return Directory.Exists(expanded) ? expanded : "";
        }

        private static bool IsSupportedSource(string path) =>
            Directory.Exists(path) ||
            (File.Exists(path) && SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()));

        private static bool PathExists(string path) => File.Exists(path) || Directory.Exists(path);

        private void UpdateProgress(int progress)
        {
            ProgressValue = progress;
        }

        private void RequestMessage(string message, bool isSuccess)
        {
            MessageRequested?.Invoke(message, isSuccess);
        }
    }
}
