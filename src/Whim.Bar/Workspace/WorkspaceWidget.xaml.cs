using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Whim.Bar;

/// <summary>
/// Interaction logic for WorkspaceWidget.xaml
/// </summary>
public partial class WorkspaceWidget : UserControl, IDisposable
{
	private readonly BarWindow _window;
	private readonly Dictionary<Button, IWorkspaceDropTarget> _dropTargets = [];
	private WorkspaceDropController? _dropController;
	private bool _disposedValue;

	/// <summary>
	/// The workspace view model.
	/// </summary>
	internal WorkspaceWidgetViewModel ViewModel { get; }

	internal WorkspaceWidget(IContext context, IMonitor monitor, Microsoft.UI.Xaml.Window window)
	{
		_window = window as BarWindow ?? throw new BarException("WorkspaceWidget requires a BarWindow");
		ViewModel = new WorkspaceWidgetViewModel(context, monitor);
		window.Closed += Window_Closed;
		UIElementExtensions.InitializeComponent(this, "Whim.Bar", "Workspace/WorkspaceWidget");
	}

	internal void SetDropController(WorkspaceDropController dropController)
	{
		if (ReferenceEquals(_dropController, dropController))
		{
			return;
		}

		if (_dropController is not null)
		{
			foreach (IWorkspaceDropTarget target in _dropTargets.Values)
			{
				_dropController.Unregister(target);
			}
		}

		_dropController = dropController;
		foreach (IWorkspaceDropTarget target in _dropTargets.Values)
		{
			_dropController.Register(target);
		}
	}

	private void WorkspaceButton_Loaded(object sender, RoutedEventArgs e)
	{
		if (sender is not Button button || button.DataContext is not WorkspaceModel workspaceModel)
		{
			return;
		}

		UnregisterWorkspaceButton(button);

		IWorkspaceDropTarget target = new WorkspaceButtonDropTarget(workspaceModel.Workspace.Id, button, _window);
		_dropTargets[button] = target;
		_dropController?.Register(target);
	}

	private void WorkspaceButton_Unloaded(object sender, RoutedEventArgs e)
	{
		if (sender is Button button)
		{
			UnregisterWorkspaceButton(button);
		}
	}

	private void UnregisterWorkspaceButton(Button button)
	{
		if (_dropTargets.Remove(button, out IWorkspaceDropTarget? target))
		{
			_dropController?.Unregister(target);
		}
	}

	private void ClearDropTargets()
	{
		foreach (IWorkspaceDropTarget target in _dropTargets.Values)
		{
			_dropController?.Unregister(target);
		}

		_dropTargets.Clear();
	}

	private void Window_Closed(object? sender, Microsoft.UI.Xaml.WindowEventArgs e)
	{
		ClearDropTargets();
		ViewModel.Dispose();
	}

	/// <summary>
	/// Create the workspace widget bar component.
	/// </summary>
	public static BarComponent CreateComponent() => new WorkspaceComponent();

	/// <inheritdoc/>
	protected virtual void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				// dispose managed state (managed objects)
				ClearDropTargets();
				_window.Closed -= Window_Closed;
			}

			// free unmanaged resources (unmanaged objects) and override finalizer
			// set large fields to null
			_disposedValue = true;
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		// Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}
}

/// <summary>
/// The bar component for the workspace widget.
/// </summary>
public record WorkspaceComponent : BarComponent
{
	/// <inheritdoc/>
	public override UserControl CreateWidget(IContext context, IMonitor monitor, Microsoft.UI.Xaml.Window window) =>
		new WorkspaceWidget(context, monitor, window);
}
