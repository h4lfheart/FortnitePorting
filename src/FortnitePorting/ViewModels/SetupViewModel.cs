using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using FortnitePorting.Controls;
using FortnitePorting.Controls.ScrollingCards;
using FortnitePorting.Framework;
using FortnitePorting.Shared.Extensions;

namespace FortnitePorting.ViewModels;

public partial class SetupViewModel : ViewModelBase
{
    [ObservableProperty] private ObservableCollection<ScrollingCardItem> _items = [];

    public override async Task Initialize()
    {
        var galleryResponse = await Api.FortnitePorting.Gallery();

        Items =
        [
            ..galleryResponse.FileNames
                .Select(fileName => new ScrollingCardItem(Path.Combine(galleryResponse.BaseUrl, fileName)))
                .Shuffle()
                .ToArray()
        ];
    }
}