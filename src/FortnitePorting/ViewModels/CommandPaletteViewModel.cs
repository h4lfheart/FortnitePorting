using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DynamicData;
using DynamicData.Binding;
using FortnitePorting.Extensions;
using FortnitePorting.Framework;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Models.CommandPalette.Sources;
using FortnitePorting.Services;
using ReactiveUI;

namespace FortnitePorting.ViewModels;

public partial class CommandPaletteViewModel : ViewModelBase
{
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _query = string.Empty;
    [ObservableProperty] private CommandPaletteEntry? _selected;

    public ReadOnlyObservableCollection<CommandPaletteEntry> Results => _results;
    public bool HasResults => _results.Count > 0;

    private readonly IReadOnlyList<ICommandSource> _sources;
    private readonly SourceList<CommandPaletteEntry> _source = new();
    private readonly ReadOnlyObservableCollection<CommandPaletteEntry> _results;

    public CommandPaletteViewModel(
        IEnumerable<ICommandSource> sources,
        CUE4ParseService ueParse,
        SupabaseService supabase)
    {
        _sources = [..sources];

        var filter = this.WhenAnyValue(x => x.Query)
            .Select(CreateFilter);

        _source.Connect()
            .Filter(filter)
            .Sort(SortExpressionComparer<CommandPaletteEntry>
                .Ascending(entry => (int) entry.Group)
                .ThenByAscending(entry => entry.Title))
            .Bind(out _results)
            .Subscribe(_ =>
            {
                ApplyGroupHeaders();
                TaskService.PostDispatcher(SyncSelection);
            });

        Observable.Merge(
                this.WhenAnyValue(x => x.IsOpen).Where(open => open).Select(_ => Unit.Default),
                ueParse.WhenAnyValue(x => x.FinishedLoading).Skip(1).Select(_ => Unit.Default),
                supabase.WhenAnyValue(x => x.IsLoggedIn).Skip(1).Select(_ => Unit.Default))
            .Where(_ => IsOpen)
            .Subscribe(_ => TaskService.PostDispatcher(ReloadSource));
    }

    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    public void Open() => IsOpen = true;

    [RelayCommand]
    public void Close() => IsOpen = false;

    [RelayCommand]
    public void MoveSelection(int delta)
    {
        if (_results.Count == 0)
            return;

        var fromIndex = Selected is null ? -1 : _results.IndexOf(Selected);
        for (var step = 1; step <= _results.Count; step++)
        {
            var index = fromIndex + delta * step;
            index %= _results.Count;
            if (index < 0)
                index += _results.Count;

            if (!_results[index].IsEnabled)
                continue;

            Selected = _results[index];
            return;
        }
    }

    [RelayCommand]
    public void ExecuteSelected()
    {
        if (Selected is not { IsEnabled: true } entry)
            return;

        Execute(entry);
    }

    public void Execute(CommandPaletteEntry entry)
    {
        Close();
        entry.Execute();
    }

    partial void OnIsOpenChanged(bool value)
    {
        if (value)
            return;

        Query = string.Empty;
        _source.Clear();
        Selected = null;
        OnPropertyChanged(nameof(HasResults));
    }

    private void ReloadSource()
    {
        var commands = _sources.SelectMany(source => source.GetCommands(Query)).ToArray();
        _source.Edit(list =>
        {
            list.Clear();
            list.AddRange(commands);
        });
    }

    private void ApplyGroupHeaders()
    {
        ECommandGroup? lastGroup = null;
        foreach (var entry in _results)
        {
            entry.ShowGroupHeader = entry.Group != lastGroup;
            lastGroup = entry.Group;
        }
    }

    private void SyncSelection()
    {
        OnPropertyChanged(nameof(HasResults));

        if (!HasResults)
        {
            Selected = null;
            return;
        }

        if (Selected is { } previous)
        {
            var match = _results.FirstOrDefault(entry =>
                entry.IsEnabled
                && entry.Group == previous.Group
                && entry.Title == previous.Title
                && entry.Subtitle == previous.Subtitle);

            if (match is not null)
            {
                Selected = match;
                return;
            }
        }

        Selected = _results.FirstOrDefault(entry => entry.IsEnabled);
    }

    private static Func<CommandPaletteEntry, bool> CreateFilter(string query)
    {
        var tokens = query.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return static _ => true;

        return entry => tokens.All(token =>
            entry.Title.Contains(token, StringComparison.OrdinalIgnoreCase)
            || entry.Group.Description.Contains(token, StringComparison.OrdinalIgnoreCase)
            || (entry.Subtitle?.Contains(token, StringComparison.OrdinalIgnoreCase) ?? false));
    }

}
