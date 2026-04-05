using System.IO;
using System.Linq;
using System.Text.Json;

namespace Whim;

internal sealed class WorkspaceConfigurationManager : IWorkspaceConfigurationManager
{
	private readonly IContext _context;
	private readonly string _configurationDirectory;

	public string? CurrentConfigurationName { get; private set; }

	public event EventHandler? ConfigurationChanged;

	public WorkspaceConfigurationManager(IContext context)
	{
		_context = context;
		_configurationDirectory = Path.Combine(_context.FileManager.SavedStateDir, "workspace-configurations");
	}

	public IReadOnlyList<string> GetConfigurationNames()
	{
		_context.FileManager.EnsureDirExists(_configurationDirectory);

		return
		[
			.. Directory
				.EnumerateFiles(_configurationDirectory, "*.json")
				.Select(path => Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(path)))
				.OrderBy(name => name, StringComparer.OrdinalIgnoreCase),
		];
	}

	public Result<Unit> Save(string name)
	{
		string normalizedName = NormalizeName(name);
		if (normalizedName.Length == 0)
		{
			return Result.FromError<Unit>(new WhimError("Workspace configuration name cannot be empty"));
		}

		_context.FileManager.EnsureDirExists(_configurationDirectory);

		string filePath = GetConfigurationFilePath(normalizedName);
		CoreSavedState savedState = CoreSavedStateUtils.CreateSavedState(_context);
		_context.FileManager.WriteAllText(filePath, JsonSerializer.Serialize(savedState));

		CurrentConfigurationName = normalizedName;
		ConfigurationChanged?.Invoke(this, EventArgs.Empty);
		return Unit.Result;
	}

	public Result<Unit> Load(string name)
	{
		string normalizedName = NormalizeName(name);
		if (normalizedName.Length == 0)
		{
			return Result.FromError<Unit>(new WhimError("Workspace configuration name cannot be empty"));
		}

		string filePath = GetConfigurationFilePath(normalizedName);
		if (!_context.FileManager.FileExists(filePath))
		{
			return Result.FromError<Unit>(new WhimError($"Workspace configuration '{normalizedName}' not found"));
		}

		CoreSavedState? savedState;
		try
		{
			savedState = JsonSerializer.Deserialize<CoreSavedState>(_context.FileManager.ReadAllText(filePath));
		}
		catch (Exception ex)
		{
			return Result.FromError<Unit>(new WhimError($"Failed to load workspace configuration '{normalizedName}'", ex));
		}

		if (savedState is null)
		{
			return Result.FromError<Unit>(new WhimError($"Workspace configuration '{normalizedName}' is empty"));
		}

		Result<Unit> applyResult = ApplySavedState(savedState);
		if (!applyResult.IsSuccessful)
		{
			return applyResult;
		}

		CurrentConfigurationName = normalizedName;
		ConfigurationChanged?.Invoke(this, EventArgs.Empty);
		return Unit.Result;
	}

	private Result<Unit> ApplySavedState(CoreSavedState savedState)
	{
		IReadOnlyList<IWorkspace> currentWorkspaces = [.. _context.Store.Pick(Pickers.PickWorkspaces())];

		while (currentWorkspaces.Count < savedState.Workspaces.Count)
		{
			SavedWorkspace savedWorkspace = savedState.Workspaces[currentWorkspaces.Count];
			Result<WorkspaceId> addResult = _context.Store.Dispatch(
				new AddWorkspaceTransform(savedWorkspace.Name, MonitorIndices: savedWorkspace.MonitorIndices)
			);
			if (!addResult.IsSuccessful)
			{
				return Result.FromError<Unit>(addResult.Error!);
			}

			currentWorkspaces = [.. _context.Store.Pick(Pickers.PickWorkspaces())];
		}

		for (int index = 0; index < savedState.Workspaces.Count && index < currentWorkspaces.Count; index++)
		{
			SavedWorkspace savedWorkspace = savedState.Workspaces[index];
			IWorkspace currentWorkspace = currentWorkspaces[index];

			if (currentWorkspace.Name != savedWorkspace.Name)
			{
				Result<bool> renameResult = _context.Store.Dispatch(
					new SetWorkspaceNameTransform(currentWorkspace.Id, savedWorkspace.Name)
				);
				if (!renameResult.IsSuccessful)
				{
					return Result.FromError<Unit>(renameResult.Error!);
				}
			}

			Result<bool> stickyMonitorResult = _context.Store.Dispatch(
				new SetWorkspaceStickyMonitorIndicesTransform(currentWorkspace.Id, savedWorkspace.MonitorIndices)
			);
			if (!stickyMonitorResult.IsSuccessful)
			{
				return Result.FromError<Unit>(stickyMonitorResult.Error!);
			}

			foreach (SavedWindow savedWindow in savedWorkspace.Windows)
			{
				if (!_context.Store.Pick(Pickers.PickWindowByHandle((HWND)savedWindow.Handle)).TryGet(out IWindow window))
				{
					continue;
				}

				Result<Unit> moveResult = _context.Store.Dispatch(
					new MoveWindowToWorkspaceTransform(currentWorkspace.Id, window.Handle)
				);
				if (!moveResult.IsSuccessful)
				{
					return moveResult;
				}

				Result<bool> positionResult = _context.Store.Dispatch(
					new MoveWindowToPointInWorkspaceTransform(currentWorkspace.Id, window.Handle, savedWindow.Rectangle.Center)
				);
				if (!positionResult.IsSuccessful)
				{
					return Result.FromError<Unit>(positionResult.Error!);
				}
			}
		}

		return Unit.Result;
	}

	private string GetConfigurationFilePath(string name) =>
		Path.Combine(_configurationDirectory, $"{Uri.EscapeDataString(name)}.json");

	private static string NormalizeName(string name) => name.Trim();
}
