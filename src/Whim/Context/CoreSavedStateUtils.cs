namespace Whim;

internal static class CoreSavedStateUtils
{
	internal static CoreSavedState CreateSavedState(IContext context)
	{
		List<SavedWorkspace> savedWorkspaces = [];
		IMonitor monitor = context.Store.Pick(PickPrimaryMonitor());

		IRectangle<int> fakeMonitorRect = new Rectangle<int>() { Height = 1000, Width = 1000 };

		foreach (IWorkspace workspace in context.Store.Pick(PickWorkspaces()))
		{
			savedWorkspaces.Add(CreateSavedWorkspace(context, workspace, fakeMonitorRect, monitor));
		}

		return new CoreSavedState(savedWorkspaces);
	}

	private static SavedWorkspace CreateSavedWorkspace(
		IContext context,
		IWorkspace workspace,
		IRectangle<int> fakeMonitorRect,
		IMonitor monitor
	)
	{
		List<SavedWindow> savedWindows = [];

		foreach (IWindowState windowState in workspace.GetActiveLayoutEngine().DoLayout(fakeMonitorRect, monitor))
		{
			Rectangle<double> scaled =
				(Rectangle<double>)MonitorHelpers.NormalizeRectangle(fakeMonitorRect, windowState.Rectangle);
			savedWindows.Add(new SavedWindow(windowState.Window.Handle, scaled));
		}

		int[]? stickyMonitorIndices = context
			.Store.Pick(PickExplicitStickyMonitorIndicesByWorkspace(workspace.Id))
			.TryGet(out IReadOnlyList<int> indices)
			? [.. indices]
			: null;

		return new SavedWorkspace(workspace.Name, savedWindows, stickyMonitorIndices);
	}
}
