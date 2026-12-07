using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;

namespace skininjector_v2.ViewModels
{
    public partial class HistoryPageViewModel : ObservableObject
    {
        public ObservableCollection<HistoryItem> History { get; } = new();

        public event Action<string, bool>? MessageRequested;
        public event Action<string>? CopyRequested;
        public event Action<string>? OpenFolderRequested;
        public event Action<Type>? NavigationRequested;

        private bool _isBusy;

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                    OnPropertyChanged(nameof(IsUiEnabled));
            }
        }

        public bool IsUiEnabled => !IsBusy;
        public bool HasHistory => History.Count > 0;

        public void LoadHistory()
        {
            try
            {
                History.Clear();
                foreach (var item in HistoryManager.Load())
                    History.Add(item);
                OnPropertyChanged(nameof(HasHistory));
            }
            catch (Exception ex)
            {
                RequestMessage($"履歴を読み込めませんでした: {ex.Message}", false);
            }
        }

        [RelayCommand]
        private void BackToHome()
        {
            NavigationRequested?.Invoke(typeof(HomePage));
        }

        [RelayCommand]
        private void DeleteAllHistory()
        {
            try
            {
                HistoryManager.Clear();
                History.Clear();
                OnPropertyChanged(nameof(HasHistory));
            }
            catch (Exception ex)
            {
                RequestMessage($"履歴を削除できませんでした: {ex.Message}", false);
            }
        }

        [RelayCommand]
        private void Copy(string? text)
        {
            if (!string.IsNullOrEmpty(text))
                CopyRequested?.Invoke(text);
        }

        [RelayCommand]
        private void OpenFolder(string? path)
        {
            if (string.IsNullOrEmpty(path))
            {
                RequestMessage("該当フォルダが削除されているため開けませんでした。", false);
                return;
            }
            
            if (File.Exists(path)) OpenFolderRequested?.Invoke(path);
            else
            {
                if (Directory.Exists(path))
                    OpenFolderRequested?.Invoke(path);
                else
                    RequestMessage("該当フォルダが削除されているため開けませんでした。", false);
            }
        }

        [RelayCommand]
        private void Restore(HistoryItem? item)
        {
            if (item == null)
                return;

            string path = item.TargetPack.FolderPath ?? "";
            if (!PathExists(path))
            {
                RequestMessage("すでにスキンデータを復元する準備ができています。マイクラの更衣室でスキンパックを再読み込みすることで復元されます。(復元するまでSkinInjector上には表示されません。)", false);
                return;
            }

            try
            {
                DeletePath(path);
                HistoryManager.Remove(item.Id);
                History.Remove(item);
                OnPropertyChanged(nameof(HasHistory));
                RequestMessage("スキンデータを復元する準備ができました。マイクラの更衣室でスキンパックを再読み込みすることで復元されます。(復元するまでSkinInjector上には表示されず、この履歴も削除されます。)", true);
            }
            catch (Exception ex)
            {
                RequestMessage($"スキンデータを削除できませんでした: {ex.Message}", false);
            }
        }

        [RelayCommand]
        private void RemoveHistory(HistoryItem? item)
        {
            if (item == null)
                return;

            try
            {
                HistoryManager.Remove(item.Id);
                History.Remove(item);
                OnPropertyChanged(nameof(HasHistory));
                RequestMessage("履歴を削除しました。", true);
            }
            catch (Exception ex)
            {
                RequestMessage($"履歴を削除できませんでした: {ex.Message}", false);
            }
        }

        [RelayCommand]
        private Task RerunAsync(HistoryItem? item) =>
            RunInjectionAsync(item, item?.Encrypted ?? true);

        [RelayCommand]
        private Task RerunEncryptedAsync(HistoryItem? item) =>
            RunInjectionAsync(item, true);

        [RelayCommand]
        private Task RerunUnencryptedAsync(HistoryItem? item) =>
            RunInjectionAsync(item, false);

        private async Task RunInjectionAsync(HistoryItem? item, bool encrypted)
        {
            if (item == null)
                return;

            if (!PathExists(item.TargetPack.FolderPath))
            {
                RequestMessage("対象のフォルダが削除されています。", false);
                return;
            }
            if (!PathExists(item.SourcePack.FolderPath))
            {
                RequestMessage("置き換え元のフォルダが削除されています。", false);
                return;
            }

            try
            {
                IsBusy = true;
                await Injector.ExecuteInjectionAsync(item.SourcePack.FolderPath!, item.TargetPack.FolderPath!, encrypted);
                RequestMessage("処理が正常に終了しました。", true);
            }
            catch (Exception ex)
            {
                RequestMessage($"エラーが発生しました: {ex.Message}", false);
            }
            finally
            {
                IsBusy = false;
                LoadHistory();
            }
        }

        private static bool PathExists(string? path) =>
            !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path));

        private static void DeletePath(string path)
        {
            if (File.Exists(path))
                File.Delete(path);
            else if (Directory.Exists(path))
                Directory.Delete(path, true);
        }

        private void RequestMessage(string message, bool isSuccess)
        {
            MessageRequested?.Invoke(message, isSuccess);
        }
    }
}
