using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using skininjector_v2.ViewModels;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace skininjector_v2
{
    public sealed partial class HomePage : Page
    {
        public HomePageViewModel ViewModel { get; } = new();

        private ContentDialog? _currentDialog;

        public HomePage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            ViewModel.MessageRequested += OnMessageRequested;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ConfigureInjectorCallbacks();
            ViewModel.Initialize();
        }

        private void OnMessageRequested(string message, bool isSuccess)
        {
            _ = DispatcherQueue.TryEnqueue(async () => await ShowMessageAsync(message, isSuccess));
        }

        private void ConfigureInjectorCallbacks()
        {
            Injector.OnError = message =>
                _ = DispatcherQueue.TryEnqueue(async () => await ShowMessageAsync(message, false));
            Injector.OnConfirm = ShowConfirmationAsync;
        }

        private async Task<bool> ShowConfirmationAsync(string message)
        {
            var completion = new TaskCompletionSource<bool>();
            _ = DispatcherQueue.TryEnqueue(async () =>
            {
                if (_currentDialog != null)
                {
                    completion.SetResult(false);
                    return;
                }

                var dialog = new ContentDialog
                {
                    Title = "警告",
                    Content = message,
                    PrimaryButtonText = "続行",
                    CloseButtonText = "キャンセル",
                    XamlRoot = XamlRoot
                };
                _currentDialog = dialog;
                try
                {
                    completion.SetResult(await dialog.ShowAsync() == ContentDialogResult.Primary);
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
                finally
                {
                    _currentDialog = null;
                }
            });
            return await completion.Task;
        }

        private async Task ShowMessageAsync(string message, bool isSuccess)
        {
            if (_currentDialog != null || XamlRoot == null)
                return;

            var dialog = new ContentDialog
            {
                Title = isSuccess ? "成功" : "エラーが発生しました。",
                Content = message,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            _currentDialog = dialog;
            try
            {
                await dialog.ShowAsync();
            }
            finally
            {
                _currentDialog = null;
                ViewModel.ProgressValue = 0;
            }
        }

        private static bool IsSupportedItem(IStorageItem item) =>
            item is StorageFolder ||
            (item is StorageFile file &&
             string.Equals(file.FileType, ".zip", StringComparison.OrdinalIgnoreCase));

        private async void WindowDragEnter(object sender, DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems))
                return;

            var deferral = e.GetDeferral();
            try
            {
                var items = await e.DataView.GetStorageItemsAsync();
                if (items.Count > 0 && IsSupportedItem(items[0]))
                    e.AcceptedOperation = DataPackageOperation.Copy;
            }
            finally
            {
                deferral.Complete();
            }
        }

        private async void WindowDrag(object sender, DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems))
                return;

            var items = await e.DataView.GetStorageItemsAsync();
            if (items.Count > 0 && IsSupportedItem(items[0]))
                ViewModel.SetSelectedSkinPackPath(items[0].Path);
        }

        private async void SelectSkinPackFolder(object sender, RoutedEventArgs e)
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(App.MainWindow.AppWindow.Id)
            {
                SuggestedStartLocation = Microsoft.Windows.Storage.Pickers.PickerLocationId.Desktop
            };
            var result = await picker.PickSingleFolderAsync();
            if (result != null)
                ViewModel.SetSelectedSkinPackPath(result.Path);
        }

        private async void SelectSkinPackFile(object sender, RoutedEventArgs e)
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.MainWindow.AppWindow.Id);
            picker.FileTypeFilter.Add(".zip");
            var result = await picker.PickSingleFileAsync();
            if (result != null)
                ViewModel.SetSelectedSkinPackPath(result.Path);
        }

        private void PackItem_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (sender is not TextBlock textBlock || textBlock.DataContext is not PackData packInfo)
                return;

            ViewModel.SelectedPack = packInfo;
            var menu = new MenuFlyout();
            var openItem = new MenuFlyoutItem { Text = "フォルダを開く" };
            openItem.Click += (_, _) => OpenPackFolder(packInfo);

            var deleteItem = new MenuFlyoutItem
            {
                Text = "元のスキンデータを復元",
                Command = ViewModel.DeleteSkinDataCommand
            };

            var copyUuidItem = new MenuFlyoutItem { Text = "このスキンパックのUUIDをコピー" };
            copyUuidItem.Click += (_, _) => CopyText(packInfo.PackUuid);

            menu.Items.Add(openItem);
            menu.Items.Add(deleteItem);
            menu.Items.Add(copyUuidItem);
            menu.ShowAt(textBlock, e.GetPosition(textBlock));
        }

        private static void OpenPackFolder(PackData packInfo)
        {
            if (packInfo.FolderPath is not string path)
                return;

            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{path}\"",
                    UseShellExecute = true
                });
            }
            else if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                    Verb = "open"
                });
            }
        }

        private static void CopyText(string? text)
        {
            if (text == null)
            {
                Debug.WriteLine("UUID が見つからない");
                return;
            }

            var dataPackage = new DataPackage();
            dataPackage.SetText(text);
            Clipboard.SetContent(dataPackage);
        }

        private void InjectHistoryButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(HistoryPage));
        }
    }
}
