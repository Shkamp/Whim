namespace Whim;

/// <summary>
/// Sets the sticky monitor indices for the given workspace.
/// </summary>
/// <param name="WorkspaceId">The workspace to update.</param>
/// <param name="MonitorIndices">The sticky monitor indices. If <see langword="null"/>, sticky monitors are cleared.</param>
public record SetWorkspaceStickyMonitorIndicesTransform(WorkspaceId WorkspaceId, int[]? MonitorIndices)
	: BaseWorkspaceTransform(WorkspaceId, SkipDoLayout: true)
{
	private protected override Result<Workspace> WorkspaceOperation(
		IContext ctx,
		IInternalContext internalCtx,
		MutableRootSector rootSector,
		Workspace workspace
	)
	{
		if (MonitorIndices is null)
		{
			rootSector.MapSector.StickyWorkspaceMonitorIndexMap =
				rootSector.MapSector.StickyWorkspaceMonitorIndexMap.Remove(workspace.Id);
			return workspace;
		}

		rootSector.MapSector.StickyWorkspaceMonitorIndexMap = rootSector.MapSector.StickyWorkspaceMonitorIndexMap.SetItem(
			workspace.Id,
			[.. MonitorIndices]
		);

		return workspace;
	}
}
