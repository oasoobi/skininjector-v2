using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using skininjector_v2.ViewModels;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace skininjector_v2
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class HomePage : Page
    {

        public HomePageViewModel ViewModel { get; } = new();


        private List<PackData> PackNameList_;

        private readonly string _legacyMinecraftPath = "%LocalAppData%\\Packages\\Microsoft.MinecraftUWP_8wekyb3d8bbwe\\LocalState\\premium_cache\\skin_packs";
        private readonly string _legacyMinecraftPreviewPath = "%LocalAppData%\\Packages\\Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe\\LocalState\\premium_cache\\skin_packs";
        private readonly string _minecraftPath = "%AppData%\\Minecraft Bedrock\\premium_cache\\skin_packs";
        private readonly string _minecraftPreviewPath = "%AppData%\\Minecraft Bedrock Preview\\premium_cache\\skin_packs";
        
        private static readonly string[] SupportedExtensions = { ".zip" };

        private string _currentTargetPath = "";
        private bool _usePreviewLegacy = false;
        private bool _useMinecraftLegacy = false;
        private ContentDialog? _currentDialog;

        private bool _isPathSelected = false;
        private bool _isTargetPackSelected = false;

        private bool _minecraftExists = false;
        private bool _minecraftPreviewExists = false;

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            Injector.OnProgress += UpDateProgress;

            await Task.Yield();

            UpdateSkinPackList();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);

            Injector.OnProgress -= UpDateProgress;
        }

        public HomePage()
        {
            InitializeComponent();

            this.NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Required;

            EditionChangedBox.SelectedIndex = -1;
            EditionChangedBox.IsEnabled = false;
            InjectProgress.Value = 0;
            DeleteSkinDataBtn.IsEnabled = false;
            
            Injector.OnError = message =>
            {
                _ = DispatcherQueue.TryEnqueue(() => ShowErrorMsg(message));
            };

            Injector.OnConfirm = async (message) =>
            {
                var tcs = new TaskCompletionSource<bool>();

                _ = DispatcherQueue.TryEnqueue(async () =>
                {
                    if (_currentDialog != null)
                    {
                        tcs.SetResult(false);
                        return;
                    }

                    var dialog = new ContentDialog
                    {
                        Title = "警告",
                        Content = message,
                        PrimaryButtonText = "続行",
                        CloseButtonText = "キャンセル",
                        XamlRoot = this.XamlRoot
                    };

                    _currentDialog = dialog;

                    try
                    {
                        var result = await dialog.ShowAsync();
                        tcs.SetResult(result == ContentDialogResult.Primary);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex);
                        tcs.SetException(ex);
                    }
                    finally
                    {
                        _currentDialog = null;
                    }
                });

                return await tcs.Task;
            };
        }

        private List<PackData> LoadAllSkinPackData()
        {
            if (string.IsNullOrEmpty(_currentTargetPath))
            {
                Logger.Info("Detecting Minecraft skin pack paths...");

                string previewPath = Environment.ExpandEnvironmentVariables(_minecraftPreviewPath);
                string legacyPreviewPath = Environment.ExpandEnvironmentVariables(_legacyMinecraftPreviewPath);

                string minecraftPath = Environment.ExpandEnvironmentVariables(_minecraftPath);
                string legacyMinecraftPath = Environment.ExpandEnvironmentVariables(_legacyMinecraftPath);

                if (Directory.Exists(previewPath))
                {
                    Logger.Info("Found Minecraft Preview skin pack path.");
                    _currentTargetPath = previewPath;
                    ViewModel.MinecraftPreviewExists = true;
                    _usePreviewLegacy = false;

                }
                else if (Directory.Exists(legacyPreviewPath))
                {
                    Logger.Info("Found legacy Minecraft Preview skin pack path.");
                    _currentTargetPath = legacyPreviewPath;
                    ViewModel.MinecraftPreviewExists = true;
                    _usePreviewLegacy = true;
                }

                if (Directory.Exists(minecraftPath))
                {
                    Logger.Info("Found Minecraft skin pack path.");
                    _currentTargetPath = minecraftPath;
                    ViewModel.MinecraftExists = true;
                    _useMinecraftLegacy = false;
                }
                else if (Directory.Exists(legacyMinecraftPath))
                {
                    Logger.Info("Found legacy Minecraft skin pack path.");
                    _currentTargetPath = legacyMinecraftPath;
                    ViewModel.MinecraftExists = true;
                    _useMinecraftLegacy = true;
                }

                MinecraftEdtionBoxItem.IsEnabled = ViewModel.MinecraftExists;
                MinecraftPreviewEdtionBoxItem.IsEnabled = ViewModel.MinecraftPreviewExists;
                
                if (!ViewModel.MinecraftExists && !ViewModel.MinecraftPreviewExists)
                {
                    Logger.Error("Minecraft skin pack path not found.");
                    ShowErrorMsg("Minecraftが見つかりませんでした。インストールされているかを確認してください。");
                }
            }
            
            Logger.Info("Getting All SkinPacks...");
            
            return PackUtils.ReadAllPacks(_currentTargetPath);
        }

        private void PackItem_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            var textBlock = sender as TextBlock;
            if (textBlock == null) return;

            var packInfo = textBlock.DataContext as PackData;
            if (packInfo == null) return;


            // メニュー作成
            var menu = new MenuFlyout();

            var openItem = new MenuFlyoutItem { Text = "フォルダを開く" };
            openItem.Click += (s, args) =>
            {
                if (File.Exists(packInfo.FolderPath))
                {
                    // zip 化されたパックはファイルの場所をエクスプローラーで開く
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{packInfo.FolderPath}\"",
                        UseShellExecute = true
                    });
                }
                else if (Directory.Exists(packInfo.FolderPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = packInfo.FolderPath,
                        UseShellExecute = true,
                        Verb = "open"
                    });
                }
            };

            var deleteItem = new MenuFlyoutItem { Text = "元のスキンデータを復元" };
            deleteItem.Click += (s, args) =>
            {
                if (packInfo.FolderPath != null)
                {
                    DeleteSkinDataByPackFolder(packInfo.FolderPath);
                }
            };

            var copyUuidItem = new MenuFlyoutItem { Text = "このスキンパックのUUIDをコピー" };
            copyUuidItem.Click += (s, args) =>
            {
                if (packInfo.PackUuid != null)
                {
                    var dataPackage = new DataPackage();
                    dataPackage.SetText(packInfo.PackUuid);
                    Clipboard.SetContent(dataPackage);
                }
                else
                {
                    Debug.WriteLine("UUID が見つからない");
                }
            };

            menu.Items.Add(openItem);
            menu.Items.Add(deleteItem);
            menu.Items.Add(copyUuidItem);

            // メニュー表示
            menu.ShowAt(textBlock, e.GetPosition(textBlock));
        }
        
        private static bool IsSupportedItem(IStorageItem item) =>
            item is StorageFolder ||
            (item is StorageFile file &&
             SupportedExtensions.Contains(file.FileType.ToLowerInvariant()));

        private async void WindowDragEnter(object sender, DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;

            // awaitするので、Deferralを取らないと判定前にドラッグ処理が終わる
            var deferral = e.GetDeferral();
            try
            {
                var items = await e.DataView.GetStorageItemsAsync();
                if (items.Count > 0 && IsSupportedItem(items[0]))
                {
                    e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                }
            }
            finally
            {
                deferral.Complete();
            }
        }


        private async void WindowDrag(object sender, DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;

            var items = await e.DataView.GetStorageItemsAsync();

            if (items.Count > 0 && IsSupportedItem(items[0]))
            {
                SelectedSkinPackPathBox.Text = items[0].Path;
            }
        }

        private void EditionChanged(object sender, SelectionChangedEventArgs e)
        {
            var comboBox = sender as ComboBox;
            if (comboBox?.SelectedItem is not ComboBoxItem selectedItem) return;
            bool isMinecraft = selectedItem.Name == "MinecraftEdtionBoxItem";


            if (selectedItem != null && comboBox != null)
            {
                string? content = comboBox.SelectedValue.ToString();
                Debug.WriteLine(content);

                if (isMinecraft)
                {
                    ChangedPath.Text = Environment.ExpandEnvironmentVariables(_minecraftPath);
                    _currentTargetPath = Environment.ExpandEnvironmentVariables(
                        _useMinecraftLegacy ? _legacyMinecraftPath : _minecraftPath);
                }
                else
                {
                    ChangedPath.Text = Environment.ExpandEnvironmentVariables(_minecraftPreviewPath);
                    _currentTargetPath = Environment.ExpandEnvironmentVariables(_usePreviewLegacy ? _legacyMinecraftPreviewPath : _minecraftPreviewPath);
                }

                try
                {
                    _isTargetPackSelected = false;
                    UpdateSkinPackList();
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
            }
        }

        private void UpdateSkinPackList()
        {
            try
            {
                PackNameList_ = LoadAllSkinPackData();

                DeleteSkinDataBtn.IsEnabled = false;
                {
                    var listView = PackNameListView;
                    if (listView != null)
                    {
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            // 検索ボックスをクリア
                            SearchBox.Text = "";
                            listView.ItemsSource = PackNameList_;
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }

        private void UpDateProgress(int progress)
        {
            InjectProgress.Value = progress;
        }

        private void PathChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is not TextBox textBox)
            {
                _isPathSelected = false;
                return;
            }

            string path = textBox.Text.Trim();
            _isPathSelected = Directory.Exists(path) ||
                              (File.Exists(path) && SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()));
        }

        private void TargetPackChanged(object sender, SelectionChangedEventArgs e)
        {
            var listView = sender as ListView;
            if (listView != null)
            {
                if (listView.SelectedIndex != -1)
                {
                    _isTargetPackSelected = true;
                    DeleteSkinDataBtn.IsEnabled = true;

                }
            }
        }

        private async void Inject(object sender, RoutedEventArgs e)
        {
            var packInfo = PackNameListView.SelectedItem as PackData;

            if (!_isPathSelected || packInfo?.FolderPath == null)
            {
                Logger.Info(_isPathSelected.ToString());
                Logger.Info(packInfo?.FolderPath);
                this.ShowErrorMsg("置き換え元のスキンパックが選択されていません。");
                return;
            }

            if (!_isTargetPackSelected)
            {
                this.ShowErrorMsg("置き換え先のスキンパックが選択されていません。");
                return;
            }


            if (!File.Exists(packInfo.FolderPath) && !Directory.Exists(packInfo.FolderPath))
            {
                this.ShowErrorMsg("置き換え元のスキンパックのパスが存在しません。");
                InjectProgress.Value = 0;
                return;
            }

            string? targetPath = packInfo.FolderPath;

            bool success = false;
            try
            {
                string sourcePath = SelectedSkinPackPathBox.Text;

                if (targetPath == null)
                {
                    this.ShowErrorMsg("置き換え元のスキンパックのパスが存在しません。");
                    return;
                }

                this.DisableUiElements();

                await Injector.ExecuteInjectionAsync(sourcePath, targetPath, EncryptCheckBox.IsChecked ?? true);
                success = true;
            }
            catch (Exception ex)
            {
                this.ShowErrorMsg($"エラーが発生しました: {ex.Message}");
            }
            finally
            {
                EnableUiElements();
                if (success)
                {
                    this.ShowMsg("処理が正常に終了しました。");
                }
            }
        }
        private void DisableUiElements()
        {
            PackNameListView.IsEnabled = false;
            SelectedSkinPackPathBox.IsEnabled = false;
            SelectSkinPackPathBtn.IsEnabled = false;
            EncryptCheckBox.IsEnabled = false;
            EditionChangedBox.IsEnabled = false;
            InjectBtn.IsEnabled = false;
            DeleteSkinDataBtn.IsEnabled = false;
            SearchBox.IsEnabled = false;
        }

        private void EnableUiElements()
        {
            PackNameListView.IsEnabled = true;
            SelectedSkinPackPathBox.IsEnabled = true;
            SelectSkinPackPathBtn.IsEnabled = true;
            EncryptCheckBox.IsEnabled = true;
            EditionChangedBox.IsEnabled = ViewModel.MinecraftExists && ViewModel.MinecraftPreviewExists;
            InjectBtn.IsEnabled = true;
            DeleteSkinDataBtn.IsEnabled = true;
            SearchBox.IsEnabled = true;
        }

        private async void SelectSkinPackFolder(object sender, RoutedEventArgs e)
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(App.MainWindow.AppWindow.Id)
            {
                SuggestedStartLocation = Microsoft.Windows.Storage.Pickers.PickerLocationId.Desktop
            };

            var result = await picker.PickSingleFolderAsync();
            if (result != null)
            {
                SelectedSkinPackPathBox.Text = result.Path;
            }
        }

        private async void SelectSkinPackFile(object sender, RoutedEventArgs e)
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.MainWindow.AppWindow.Id);
            picker.FileTypeFilter.Add(".zip");
            
            var result = await picker.PickSingleFileAsync();
            if (result != null)
            {
                SelectedSkinPackPathBox.Text = result.Path;
            }
        }

        private void DeleteSkinData(object sender, RoutedEventArgs e)
        {
            var packInfo = PackNameListView.SelectedItem as PackData;
            if (packInfo == null)
            {
                this.ShowErrorMsg("復元するスキンパックが選択されていません。");
                return;
            }
            string? targetPath = packInfo.FolderPath;
            if (targetPath == null)
            {
                this.ShowErrorMsg("復元するスキンパックのパスが存在しません。");
                return;
            }
            else
            {
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                else if (Directory.Exists(targetPath))
                {
                    Directory.Delete(targetPath, true);
                }
                InjectProgress.Value = 100;
                this.ShowMsg("スキンデータを復元する準備ができました。マイクラの更衣室でスキンパックを再読み込みすることで復元されます。(復元するまでSkinInjector上には表示されません。)");
                UpdateSkinPackList();
                DeleteSkinDataBtn.IsEnabled = false;
                _isTargetPackSelected = false;
            }
        }

        private void DeleteSkinDataByPackFolder(string folderPath)
        {
            string? targetPath = folderPath;
            if (targetPath == null)
            {
                this.ShowErrorMsg("復元するスキンパックのパスが存在しません。");
                return;
            }
            else
            {
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                else if (Directory.Exists(targetPath))
                {
                    Directory.Delete(targetPath, true);
                }
                InjectProgress.Value = 100;
                this.ShowMsg("スキンデータを復元する準備ができました。マイクラの更衣室でスキンパックを再読み込みすることで復元されます。(復元するまでSkinInjector上には表示されません。)");
                UpdateSkinPackList();
                DeleteSkinDataBtn.IsEnabled = false;
                _isTargetPackSelected = false;
            }
        }

        private async void ShowErrorMsg(String text)
        {
            if (_currentDialog != null) return;

            var xamlRoot = this.XamlRoot;

            if (xamlRoot == null)
            {
                Debug.WriteLine("HomePage の XamlRoot が null です");
                return;
            }

            var dialog = new ContentDialog
            {
                Title = "エラーが発生しました。",
                Content = $"{text}",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            _currentDialog = dialog;
            InjectProgress.Value = 0;
            Debug.WriteLine(text);
            await dialog.ShowAsync();
            _currentDialog = null;
        }

        private async void ShowMsg(String text)
        {
            if (_currentDialog != null)
                return; // すでに開いているので何もしない
            var dialog = new ContentDialog
            {
                Title = "成功",
                Content = $"{text}",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot

            };
            _currentDialog = dialog;
            await dialog.ShowAsync();
            _currentDialog = null;
            InjectProgress.Value = 0;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string searchText = SearchBox.Text.Trim().ToLower();

            if (string.IsNullOrWhiteSpace(searchText))
            {
                PackNameListView.ItemsSource = PackNameList_;
            }
            else
            {
                if (Guid.TryParse(searchText, out Guid guid)) //uuid検索
                {
                    var filteredByUUID = PackNameList_
                        .Where(p => p.PackUuid != null && p.PackUuid.Equals(guid.ToString(), StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    PackNameListView.ItemsSource = filteredByUUID;
                }
                else //パック名検索にフォールバック
                {
                    var filtered = PackNameList_
                    .Where(p => p.PackName != null && p.PackName.ToLower().Contains(searchText))
                    .ToList();
                    PackNameListView.ItemsSource = filtered;
                }
            }

            // 選択状態をリセット
            _isTargetPackSelected = false;
            DeleteSkinDataBtn.IsEnabled = false;
        }

        private void ReloadSkinPackList(object sender, RoutedEventArgs e)
        {
            UpdateSkinPackList();
        }

        private void InjectHistoryButton_Click(object sender, RoutedEventArgs e)
        {
            this.Frame.Navigate(typeof(HistoryPage));
        }

    }

    public class PackData
    {
        public string? FolderPath { get; set; }
        public string? PackName { get; set; }

        public string? PackUuid { get; set; }
    }
}
