using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using KDPVolumeFormatter.ViewModels;
using System.Diagnostics;

namespace KDPVolumeFormatter.Views;

public partial class MainWindow : Window
{
    private bool _isCoverDragging;
    private Point _lastCoverPointerPos;
    private double _pendingDragDx;
    private double _pendingDragDy;
    private readonly Stopwatch _dragFrameWatch = Stopwatch.StartNew();
    private long _lastDragFrameMs;
    private const int DragFrameIntervalMs = 16;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void CoverImagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainViewModel) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _isCoverDragging = true;
        _lastCoverPointerPos = sender is Visual v ? e.GetPosition(v) : e.GetPosition(this);
        _pendingDragDx = 0;
        _pendingDragDy = 0;
        _lastDragFrameMs = _dragFrameWatch.ElapsedMilliseconds;
        if (sender is IInputElement ie)
            e.Pointer.Capture(ie);
        e.Handled = true;
    }

    private void CoverImagePointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isCoverDragging) return;
        if (DataContext is not MainViewModel vm) return;
        var pos = sender is Visual v ? e.GetPosition(v) : e.GetPosition(this);
        var delta = pos - _lastCoverPointerPos;
        _lastCoverPointerPos = pos;
        _pendingDragDx += delta.X;
        _pendingDragDy += delta.Y;
        var nowMs = _dragFrameWatch.ElapsedMilliseconds;
        if (nowMs - _lastDragFrameMs >= DragFrameIntervalMs)
        {
            vm.NudgeCoverFrameFromPreviewDrag(_pendingDragDx, _pendingDragDy);
            _pendingDragDx = 0;
            _pendingDragDy = 0;
            _lastDragFrameMs = nowMs;
        }
        e.Handled = true;
    }

    private void CoverImagePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isCoverDragging && DataContext is MainViewModel vm && (Math.Abs(_pendingDragDx) > 0.01 || Math.Abs(_pendingDragDy) > 0.01))
            vm.NudgeCoverFrameFromPreviewDrag(_pendingDragDx, _pendingDragDy);
        _pendingDragDx = 0;
        _pendingDragDy = 0;
        _isCoverDragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void CoverImagePointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _pendingDragDx = 0;
        _pendingDragDy = 0;
        _isCoverDragging = false;
    }

    private void CoverImagePointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.NudgeCoverZoomFromWheel(e.Delta.Y);
        e.Handled = true;
    }
}
