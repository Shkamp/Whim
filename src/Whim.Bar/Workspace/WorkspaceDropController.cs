using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Win32.Foundation;

namespace Whim.Bar;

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
	private bool _disposedValue;

	public WorkspaceDropController(IContext context)
	{
		_context = context;
		_context.Store.WindowEvents.WindowMoveEnded += WindowEvents_WindowMoveEnded;
	}

	internal void Register(IWorkspaceDropTarget target)
	{
		if (!_targets.Contains(target))
		{
			_targets.Add(target);
		}
	}

	internal void Unregister(IWorkspaceDropTarget target) => _targets.Remove(target);

	private void WindowEvents_WindowMoveEnded(object? sender, WindowMoveEndedEventArgs e)
	{
		if (e.CursorDraggedPoint is not IPoint<int> point || e.MovedEdges is not null)
		{
			return;
		}

		_context.NativeManager.TryEnqueue(() => HandleWindowMoveEnded(e.Window.Handle, point));
	}

	internal void HandleWindowMoveEnded(HWND windowHandle, IPoint<int> point)
	{
		IWorkspaceDropTarget? target = _targets.FirstOrDefault(t => t.Contains(point));
		if (target is null)
		{
			return;
		}

		_context.Store.Dispatch(new MoveWindowToWorkspaceTransform(target.WorkspaceId, windowHandle));
	}

	private void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				_context.Store.WindowEvents.WindowMoveEnded -= WindowEvents_WindowMoveEnded;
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