using System;
using System.Collections.Generic;

namespace Whim;

/// <summary>
/// Saves and loads named workspace configurations.
/// </summary>
public interface IWorkspaceConfigurationManager
{
	/// <summary>
	/// The name of the most recently saved or loaded workspace configuration.
	/// </summary>
	string? CurrentConfigurationName { get; }

	/// <summary>
	/// Raised whenever the available configurations or current configuration name changes.
	/// </summary>
	event EventHandler? ConfigurationChanged;

	/// <summary>
	/// Gets the available configuration names.
	/// </summary>
	/// <returns>The saved configuration names.</returns>
	IReadOnlyList<string> GetConfigurationNames();

	/// <summary>
	/// Saves the current workspace state under the given <paramref name="name"/>.
	/// </summary>
	/// <param name="name">The configuration name.</param>
	/// <returns>The result of the save operation.</returns>
	Result<Unit> Save(string name);

	/// <summary>
	/// Loads the workspace state stored under the given <paramref name="name"/>.
	/// </summary>
	/// <param name="name">The configuration name.</param>
	/// <returns>The result of the load operation.</returns>
	Result<Unit> Load(string name);
}
