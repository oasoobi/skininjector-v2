using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using skininjector_v2.ViewModels;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;

namespace skininjector_v2
{
    public sealed partial class HistoryPage : Page
    {
        public HistoryPageViewModel ViewModel { get; } = new();

        private ContentDialog? _currentDialog;

        public HistoryPage()
        {
            InitializeComponent();
            ViewModel.MessageRequested += OnMessageRequested;
            ViewModel.CopyRequested += CopyText;
            ViewModel.OpenFolderRequested += OpenFolder;
            ViewModel.NavigationRequested += type => Frame.Navigate(type);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ConfigureInjectorCallbacks();
            ViewModel.LoadHistory();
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
            }
        }

        private static void CopyText(string text)
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(text);
            Clipboard.SetContent(dataPackage);
        }

        private void OpenFolder(string path)
        {
            try
            {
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
            catch (Exception ex)
            {
                Logger.Error(ex.Message);
                _ = ShowMessageAsync($"フォルダを開けませんでした: {ex.Message}", false);
            }
        }
    }
}
