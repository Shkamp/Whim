using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Whim.Bar;

/// <summary>
/// Interaction logic for WorkspaceWidget.xaml
/// </summary>
public partial class WorkspaceWidget : UserControl, IDisposable
{
	private const string DefaultConfigurationLabel = "Configs";

	private readonly BarWindow _window;
	private readonly IWorkspaceConfigurationManager _configurationManager;
	private readonly Dictionary<Button, IWorkspaceDropTarget> _dropTargets = [];
	private WorkspaceDropController? _dropController;
	private Guid? _hoveredWorkspaceId;
	private IReadOnlyList<string> _configurationNames = [];
	private bool _disposedValue;

	/// <summary>
	/// The workspace view model.
	/// </summary>
	internal WorkspaceWidgetViewModel ViewModel { get; }

	internal WorkspaceWidget(IContext context, IMonitor monitor, Microsoft.UI.Xaml.Window window)
	{
		_configurationManager = context.WorkspaceConfigurationManager;
		_window = window as BarWindow ?? throw new BarException("WorkspaceWidget requires a BarWindow");
		ViewModel = new WorkspaceWidgetViewModel(context, monitor);
		window.Closed += Window_Closed;
		_configurationManager.ConfigurationChanged += ConfigurationManager_ConfigurationChanged;
		UIElementExtensions.InitializeComponent(this, "Whim.Bar", "Workspace/WorkspaceWidget");
		RefreshConfigurationDropdown();
	}

	private void ConfigurationManager_ConfigurationChanged(object? sender, EventArgs e) => RefreshConfigurationDropdown();

	private void RefreshConfigurationDropdown()
	{
		_configurationNames = _configurationManager.GetConfigurationNames();
		ConfigurationDropDown.ItemsSource = _configurationNames;
		ConfigurationDropDown.SelectedItem = _configurationManager.CurrentConfigurationName ?? DefaultConfigurationLabel;
	}

	private async void ConfigurationDropDown_SelectedItemChanged(object? sender, EventArgs e)
	{
		string? selectedConfigurationName = ConfigurationDropDown.SelectedItem;
		if (string.IsNullOrWhiteSpace(selectedConfigurationName))
		{
			return;
		}

		if (!_configurationNames.Any(name => string.Equals(name, selectedConfigurationName, StringComparison.OrdinalIgnoreCase)))
		{
			return;
		}

		Result<Unit> loadResult = _configurationManager.Load(selectedConfigurationName);
		if (!loadResult.IsSuccessful)
		{
			await ShowErrorDialogAsync(loadResult.Error?.Message ?? "Failed to load workspace configuration");
			RefreshConfigurationDropdown();
		}
	}

	private async void SaveButton_Click(object sender, RoutedEventArgs e)
	{
		string? configurationName = _configurationManager.CurrentConfigurationName;
		if (string.IsNullOrWhiteSpace(configurationName))
		{
			configurationName = await PromptForConfigurationNameAsync("Save workspace configuration", null);
			if (configurationName is null)
			{
				return;
			}
		}

		Result<Unit> saveResult = _configurationManager.Save(configurationName);
		if (!saveResult.IsSuccessful)
		{
			await ShowErrorDialogAsync(saveResult.Error?.Message ?? "Failed to save workspace configuration");
			return;
		}

		RefreshConfigurationDropdown();
	}

	private async void SaveAsButton_Click(object sender, RoutedEventArgs e)
	{
		string? configurationName = await PromptForConfigurationNameAsync(
			"Save workspace configuration as",
			_configurationManager.CurrentConfigurationName
		);
		if (configurationName is null)
		{
			return;
		}

		Result<Unit> saveResult = _configurationManager.Save(configurationName);
		if (!saveResult.IsSuccessful)
		{
			await ShowErrorDialogAsync(saveResult.Error?.Message ?? "Failed to save workspace configuration");
			return;
		}

		RefreshConfigurationDropdown();
	}

	private async Task<string?> PromptForConfigurationNameAsync(string title, string? initialText)
	{
		if (XamlRoot is null)
		{
			return null;
		}

		TextBox input = new()
		{
			Text = initialText ?? string.Empty,
			PlaceholderText = "Configuration name",
		};

		ContentDialog dialog = new()
		{
			Title = title,
			Content = input,
			PrimaryButtonText = "Save",
			CloseButtonText = "Cancel",
			DefaultButton = ContentDialogButton.Primary,
			XamlRoot = XamlRoot,
		};

		dialog.PrimaryButtonClick += (_, args) =>
		{
			if (string.IsNullOrWhiteSpace(input.Text))
			{
				args.Cancel = true;
			}
		};

		ContentDialogResult result = await dialog.ShowAsync();
		return result == ContentDialogResult.Primary ? input.Text.Trim() : null;
	}

	private async Task ShowErrorDialogAsync(string message)
	{
		if (XamlRoot is null)
		{
			return;
		}

		ContentDialog dialog = new()
		{
			Title = "Workspace Configuration",
			Content = message,
			CloseButtonText = "OK",
			XamlRoot = XamlRoot,
		};

		await dialog.ShowAsync();
	}

	internal void SetDropController(WorkspaceDropController dropController)
	{
		if (ReferenceEquals(_dropController, dropController))
		{
			return;
		}

		if (_dropController is not null)
		{
			_dropController.HoverTargetChanged -= DropController_HoverTargetChanged;
			foreach (IWorkspaceDropTarget target in _dropTargets.Values)
			{
				_dropController.Unregister(target);
			}
		}

		_dropController = dropController;
		_dropController.HoverTargetChanged += DropController_HoverTargetChanged;
		foreach (IWorkspaceDropTarget target in _dropTargets.Values)
		{
			_dropController.Register(target);
		}

		UpdateHoverFeedback(_dropController.HoveredWorkspaceId);
	}

	private void DropController_HoverTargetChanged(object? sender, WorkspaceHoverChangedEventArgs e) =>
		UpdateHoverFeedback(e.HoveredWorkspaceId);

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
		UpdateWorkspaceButtonHover(button, target.WorkspaceId == _hoveredWorkspaceId);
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
			ClearWorkspaceButtonHover(button);
		}
	}

	private void UpdateHoverFeedback(Guid? hoveredWorkspaceId)
	{
		if (_hoveredWorkspaceId == hoveredWorkspaceId)
		{
			return;
		}

		_hoveredWorkspaceId = hoveredWorkspaceId;
		foreach ((Button button, IWorkspaceDropTarget target) in _dropTargets)
		{
			UpdateWorkspaceButtonHover(button, target.WorkspaceId == hoveredWorkspaceId);
		}
	}

	private static void UpdateWorkspaceButtonHover(Button button, bool isHovered)
	{
		if (isHovered)
		{
			button.Background = CreateBrush("bar:active_workspace:background");
			button.Foreground = CreateBrush("bar:active_workspace:foreground");
			button.BorderBrush = CreateBrush("bar:hover:foreground");
			button.BorderThickness = new Thickness(1);
		}
		else
		{
			ClearWorkspaceButtonHover(button);
		}
	}

	private static void ClearWorkspaceButtonHover(Button button)
	{
		button.ClearValue(Control.BackgroundProperty);
		button.ClearValue(Control.ForegroundProperty);
		button.ClearValue(Control.BorderBrushProperty);
		button.ClearValue(Control.BorderThicknessProperty);
	}

	private static SolidColorBrush CreateBrush(string resourceKey) =>
		new((Windows.UI.Color)Application.Current.Resources[resourceKey]);

	private void ClearDropTargets()
	{
		foreach ((Button button, IWorkspaceDropTarget target) in _dropTargets)
		{
			_dropController?.Unregister(target);
			ClearWorkspaceButtonHover(button);
		}

		_hoveredWorkspaceId = null;
		_dropTargets.Clear();
	}

	private void Window_Closed(object? sender, Microsoft.UI.Xaml.WindowEventArgs e)
	{
		Dispose();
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
				_configurationManager.ConfigurationChanged -= ConfigurationManager_ConfigurationChanged;
				if (_dropController is not null)
				{
					_dropController.HoverTargetChanged -= DropController_HoverTargetChanged;
				}

				ClearDropTargets();
				ViewModel.Dispose();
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
