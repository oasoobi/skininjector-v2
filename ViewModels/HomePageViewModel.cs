using CommunityToolkit.Mvvm.ComponentModel;

namespace skininjector_v2.ViewModels
{
    public partial class HomePageViewModel : ObservableObject
    {
        public bool EditionChangedEnabled => MinecraftExists && MinecraftPreviewExists;

        public int SelectedEditionIndex =>
            MinecraftExists ? 0 : MinecraftPreviewExists ? 1 : -1;

        [ObservableProperty]
        private bool minecraftExists;

        [ObservableProperty]
        private bool minecraftPreviewExists;

        

        partial void OnMinecraftExistsChanged(bool value)
        {
            OnPropertyChanged(nameof(EditionChangedEnabled));
            OnPropertyChanged(nameof(SelectedEditionIndex));
        }

        partial void OnMinecraftPreviewExistsChanged(bool value)
        {
            OnPropertyChanged(nameof(EditionChangedEnabled));
            OnPropertyChanged(nameof(SelectedEditionIndex));
        }

    }
}
