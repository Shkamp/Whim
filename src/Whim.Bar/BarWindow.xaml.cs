using System.Collections.Generic;
using Microsoft.UI.Xaml.Controls;

namespace Whim.Bar;

/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class BarWindow : Microsoft.UI.Xaml.Window, System.IDisposable
{
	private readonly IContext _context;
	private readonly BarConfig _barConfig;
	private readonly IMonitor _monitor;
	private readonly WorkspaceDropController _workspaceDropController;
	private readonly WindowBackdropController _backdropController;

	/// <summary>
	/// The current window state.
	/// </summary>
	public IWindowState WindowState { get; }

	/// <summary>
	/// Creates a new bar window.
	/// </summary>
	/// <param name="context"></param>
	/// <param name="barConfig"></param>
	/// <param name="monitor"></param>
	/// <param name="workspaceDropController"></param>
	/// <exception cref="BarException"></exception>
	internal BarWindow(IContext context, BarConfig barConfig, IMonitor monitor, WorkspaceDropController workspaceDropController)
	{
		_context = context;
		_barConfig = barConfig;
		_monitor = monitor;
		_workspaceDropController = workspaceDropController;

		UIElementExtensions.InitializeComponent(this, "Whim.Bar", "BarWindow");

		IWindow window = _context
			.CreateWindow(this.GetHandle())
			.OrInvoke(() => throw new BarException("Window was unexpectedly null"));

		WindowState = new WindowState()
		{
			Window = window,
			Rectangle = GetUpdatedRectangle(),
			WindowSize = WindowSize.Normal,
		};

		// Workaround for https://github.com/microsoft/microsoft-ui-xaml/issues/3689
		Title = "Whim Bar";
		_context.NativeManager.HideCaptionButtons(WindowState.Window.Handle);
		this.SetIsShownInSwitchers(false);
		_backdropController = new(this, barConfig.Backdrop);

		// Set up the bar.
		AddWidgets(LeftPanel, _barConfig.LeftComponents);
		AddWidgets(CenterPanel, _barConfig.CenterComponents);
		AddWidgets(RightPanel, _barConfig.RightComponents);
	}

	private void AddWidgets(Panel panel, IEnumerable<BarComponent> components)
	{
		foreach (BarComponent component in components)
		{
			UserControl widget = component.CreateWidget(_context, _monitor, this);
			if (widget is WorkspaceWidget workspaceWidget)
			{
				workspaceWidget.SetDropController(_workspaceDropController);
			}

			panel.Children.Add(widget);
		}
	}

	internal void UpdateRect()
	{
		WindowState.Rectangle = GetUpdatedRectangle();
	}

	private Rectangle<int> GetUpdatedRectangle()
	{
		double scaleFactor = _monitor.ScaleFactor;
		double scale = scaleFactor / 100.0;

		return new Rectangle<int>()
		{
			X = _monitor.WorkingArea.X,
			Y = _monitor.WorkingArea.Y,
			Width = _monitor.WorkingArea.Width,
			Height = (int)(_barConfig.Height * scale),
		};
	}

	/// <inheritdoc />
	public void Dispose()
	{
		_backdropController.Dispose();
	}
}
