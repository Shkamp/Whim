using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Win32.Foundation;

namespace Whim.Bar;

internal sealed class WorkspaceHoverChangedEventArgs(Guid? hoveredWorkspaceId) : EventArgs
{
	public Guid? HoveredWorkspaceId { get; } = hoveredWorkspaceId;
}

internal interface IWorkspaceDropTarget
{
	Guid WorkspaceId { get; }

	bool Contains(IPoint<int> point);
}

internal sealed class WorkspaceButtonDropTarget(Guid workspaceId, FrameworkElement element, BarWindow window)
	: IWorkspaceDropTarget
{
	public Guid WorkspaceId { get; } = workspaceId;

	public bool Contains(IPoint<int> point) => GetBounds()?.ContainsPoint(point) ?? false;

	private Rectangle<int>? GetBounds()
	{
		if (!element.IsLoaded || element.XamlRoot is not XamlRoot xamlRoot)
		{
			return null;
		}

		Point topLeft = element.TransformToVisual(null).TransformPoint(new Point());
		double scale = xamlRoot.RasterizationScale;

		return new Rectangle<int>()
		{
			X = window.WindowState.Rectangle.X + (int)Math.Round(topLeft.X * scale),
			Y = window.WindowState.Rectangle.Y + (int)Math.Round(topLeft.Y * scale),
			Width = (int)Math.Round(element.ActualWidth * scale),
			Height = (int)Math.Round(element.ActualHeight * scale),
		};
	}
}

internal sealed class WorkspaceDropController : IDisposable
{
	private readonly IContext _context;
	private readonly List<IWorkspaceDropTarget> _targets = [];
	private IWorkspaceDropTarget? _hoveredTarget;
	private HWND _draggedWindowHandle;
	private bool _disposedValue;

	public event EventHandler<WorkspaceHoverChangedEventArgs>? HoverTargetChanged;

	public Guid? HoveredWorkspaceId => _hoveredTarget?.WorkspaceId;

	public WorkspaceDropController(IContext context)
	{
		_context = context;
		_context.Store.WindowEvents.WindowMoveStarted += WindowEvents_WindowMoveStarted;
		_context.Store.WindowEvents.WindowMoved += WindowEvents_WindowMoved;
		_context.Store.WindowEvents.WindowMoveEnded += WindowEvents_WindowMoveEnded;
	}

	internal void Register(IWorkspaceDropTarget target)
	{
		if (!_targets.Contains(target))
		{
			_targets.Add(target);
		}
	}

	internal void Unregister(IWorkspaceDropTarget target)
	{
		if (_targets.Remove(target) && ReferenceEquals(_hoveredTarget, target))
		{
			UpdateHoveredTarget(null);
		}
	}

	private void WindowEvents_WindowMoveStarted(object? sender, WindowMoveStartedEventArgs e) =>
		HandleWindowMoveEvent(e.Window.Handle, e.CursorDraggedPoint, e.MovedEdges, isDrop: false);

	private void WindowEvents_WindowMoved(object? sender, WindowMovedEventArgs e) =>
		HandleWindowMoveEvent(e.Window.Handle, e.CursorDraggedPoint, e.MovedEdges, isDrop: false);

	private void WindowEvents_WindowMoveEnded(object? sender, WindowMoveEndedEventArgs e)
	{
		HandleWindowMoveEvent(e.Window.Handle, e.CursorDraggedPoint, e.MovedEdges, isDrop: true);
	}

	private void HandleWindowMoveEvent(HWND windowHandle, IPoint<int>? point, Direction? movedEdges, bool isDrop)
	{
		if (point is not IPoint<int> draggedPoint || movedEdges is not null)
		{
			if (isDrop)
			{
				_context.NativeManager.TryEnqueue(ClearHoveredTarget);
			}

			return;
		}

		_context.NativeManager.TryEnqueue(() => HandleWindowMove(windowHandle, draggedPoint, isDrop));
	}

	internal void HandleWindowMove(HWND windowHandle, IPoint<int> point, bool isDrop)
	{
		if (_draggedWindowHandle != default && _draggedWindowHandle != windowHandle)
		{
			_context.NativeManager.ResetWindowOpacity(_draggedWindowHandle);
		}

		_draggedWindowHandle = windowHandle;

		IWorkspaceDropTarget? target = _targets.FirstOrDefault(t => t.Contains(point));
		UpdateHoveredTarget(target);

		if (!isDrop || target is null)
		{
			return;
		}

		_context.Store.Dispatch(new MoveWindowToWorkspaceTransform(target.WorkspaceId, windowHandle));
		ClearHoveredTarget();
	}

	private void ClearHoveredTarget()
	{
		UpdateHoveredTarget(null);
		UpdateDraggedWindowOpacity(false);
	}

	private void UpdateHoveredTarget(IWorkspaceDropTarget? target)
	{
		if (ReferenceEquals(_hoveredTarget, target))
		{
			return;
		}

		_hoveredTarget = target;
		HoverTargetChanged?.Invoke(this, new WorkspaceHoverChangedEventArgs(_hoveredTarget?.WorkspaceId));
		UpdateDraggedWindowOpacity(_hoveredTarget is not null);
	}

	private void UpdateDraggedWindowOpacity(bool isHovered)
	{
		if (_draggedWindowHandle == default)
		{
			return;
		}

		if (isHovered)
		{
			_context.NativeManager.SetWindowOpacity(_draggedWindowHandle, 192);
		}
		else
		{
			_context.NativeManager.ResetWindowOpacity(_draggedWindowHandle);
			_draggedWindowHandle = default;
		}
	}

	private void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				ClearHoveredTarget();
				_context.Store.WindowEvents.WindowMoveEnded -= WindowEvents_WindowMoveEnded;
				_context.Store.WindowEvents.WindowMoved -= WindowEvents_WindowMoved;
				_context.Store.WindowEvents.WindowMoveStarted -= WindowEvents_WindowMoveStarted;
			}

			_disposedValue = true;
		}
	}

	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}
}