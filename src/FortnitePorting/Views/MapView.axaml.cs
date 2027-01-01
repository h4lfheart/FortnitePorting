using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using DynamicData;
using ReactiveUI;
using FortnitePorting.Extensions;
using FortnitePorting.Framework;
using FortnitePorting.Models.Information;
using FortnitePorting.Models.Map;
using FortnitePorting.Shared.Extensions;
using FortnitePorting.ViewModels;

namespace FortnitePorting.Views;

public partial class MapView : ViewBase<MapViewModel>
{
    private Point _lastPointerPosition;
    private IDisposable? _selectedMapSubscription;
    
    public MapView()
    {
        InitializeComponent();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        _selectedMapSubscription?.Dispose();
        _selectedMapSubscription = ViewModel.WhenAnyValue(vm => vm.SelectedMap)
            .WhereNotNull()
            .Subscribe(UpdateSelectedMapOverlay);
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        _selectedMapSubscription?.Dispose();
        _selectedMapSubscription = null;

        base.OnUnloaded(e);
    }

    private void UpdateSelectedMapOverlay(WorldPartitionMap selectedMap)
    {
        selectedMap.UpdateOverlaySizes(MapImage.Bounds.Width, MapImage.Bounds.Height);
        GridOverlay.InvalidateVisual();
    }

    private void OnMapStageSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var size = Math.Min(e.NewSize.Width, e.NewSize.Height);
        if (size <= 0) return;

        MapBorder.Width = size;
        MapBorder.Height = size;
    }

    private void OnMapImageSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        ViewModel.SelectedMap?.UpdateOverlaySizes(e.NewSize.Width, e.NewSize.Height);
        GridOverlay.InvalidateVisual();
    }

    private void OnPOIPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is not Control { DataContext: MapPOI poi }) return;

        ViewModel.SelectedMap?.SetHoveredPOI(poi);
    }

    private void OnPOIPointerExited(object? sender, PointerEventArgs e)
    {
        ViewModel.SelectedMap?.SetHoveredPOI(null);
    }

    private void OnPOIPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: MapPOI poi }) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        ViewModel.SelectedMap?.TogglePOISelection(poi);
        e.Handled = true;
    }

    private void OnZoomInClicked(object? sender, RoutedEventArgs e) => ZoomBy(1.25);

    private void OnZoomOutClicked(object? sender, RoutedEventArgs e) => ZoomBy(1.0 / 1.25);

    private async void OnMapPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control) return;
        if (control.DataContext is not WorldPartitionGridMap map) return;

        await map.CopyID();
    }

    private void OnScrollWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not Control control) return;

        var scaleFactor = e.Delta.Y > 0 ? 1.1 : 1.0 / 1.1;
        var position = e.GetPosition(control) - new Point(control.Bounds.Width / 2, control.Bounds.Height / 2);
        ZoomBy(scaleFactor, position);
    }

    private void ZoomBy(double scaleFactor, Point? center = null)
    {
        var currentScale = ViewModel.MapMatrix.ScaleX();
        if (scaleFactor > 1 && currentScale >= MapViewModel.MaxZoomScale) return;

        var targetScale = currentScale * scaleFactor;
        if (targetScale > MapViewModel.MaxZoomScale)
            scaleFactor = MapViewModel.MaxZoomScale / currentScale;

        var origin = center ?? new Point(0, 0);
        var newMatrix = ScaleMatrixAtPoint(ViewModel.MapMatrix, scaleFactor, origin.X, origin.Y);
        if (newMatrix.ScaleX() <= 1 || newMatrix.ScaleY() <= 1)
        {
            ViewModel.MapMatrix = Matrix.Identity;
        }
        else
        {
            ViewModel.MapMatrix = ClampBounds(newMatrix, MapBox.Bounds.Width, MapBox.Bounds.Height);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control) return;

        var currentPoint = e.GetCurrentPoint(this);
        if (!currentPoint.Properties.IsRightButtonPressed)
        {
            _lastPointerPosition = currentPoint.Position;
            return;
        }

        var delta = currentPoint.Position - _lastPointerPosition;
        var translatedMatrix = ViewModel.MapMatrix * Matrix.CreateTranslation(delta.X, delta.Y);

        ViewModel.MapMatrix = ClampBounds(translatedMatrix, control.Bounds.Width, control.Bounds.Height);
        _lastPointerPosition = currentPoint.Position;
    }

    private static Matrix ClampBounds(Matrix matrix, double width, double height)
    {
        var scaledWidth = width * matrix.ScaleX();
        var scaledHeight = height * matrix.ScaleY();

        var maxTranslateX = Math.Max(0, (scaledWidth - width) / 2);
        var maxTranslateY = Math.Max(0, (scaledHeight - height) / 2);

        var translationX = matrix.OffsetX();
        var translationY = matrix.OffsetY();

        var clampedTranslateX = scaledWidth > width ? Math.Clamp(translationX, -maxTranslateX, maxTranslateX) : 0;
        var clampedTranslateY = scaledHeight > height ? Math.Clamp(translationY, -maxTranslateY, maxTranslateY) : 0;

        return Matrix.CreateTranslation(clampedTranslateX - translationX, clampedTranslateY - translationY) * matrix;
    }

    private static Matrix ScaleMatrixAtPoint(Matrix matrix, double scale, double centerX, double centerY)
    {
        return Matrix.CreateTranslation(-centerX, -centerY) *
               Matrix.CreateScale(scale, scale) *
               Matrix.CreateTranslation(centerX, centerY) *
               matrix;
    }

    private void OnMapDeleteClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control control) return;
        if (control.DataContext is not WorldPartitionGridMap map) return;

        ViewModel.SelectedMap.SelectedMaps.Remove(map);
    }

    private void OnAddMapPressed(object? sender, EventArgs e)
    {
        var mapInfo = new MapInfo("Unnamed", string.Empty);
        var map = new WorldPartitionMap(mapInfo);
        ViewModel.Maps.Add(map);
        ViewModel.SelectedMap = map;
        ViewModel.UseMapInfoCreator = true;
        
        AppSettings.Application.LocalMapInfos.Add(mapInfo);
    }
}