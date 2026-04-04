using System.IO;
using System.Reflection;

namespace Whim.Tests;

public class ConfigLoaderTests
{
	[Fact]
	public void NormalizeScriptReferences_RewritesStaleWhimInstallPaths()
	{
		// Given
		Assembly assembly = typeof(ConfigLoader).Assembly;
		string assemblyDir = Path.GetDirectoryName(assembly.Location)!;
		string staleInstallRoot = @"C:\Program Files\Whim";
		string rawConfig = string.Join(
			Environment.NewLine,
			[
				"#nullable enable",
				$"#r \"{staleInstallRoot}\\whim.dll\"",
				$"#r \"{staleInstallRoot}\\plugins\\Whim.Bar\\Whim.Bar.dll\"",
				$"#r \"{staleInstallRoot}\\plugins\\Whim.Yaml\\Whim.Yaml.dll\"",
				"using Whim.Bar;",
				"using Whim.Yaml;",
				"return DoConfig;",
			]
		);

		// When
		string normalized = ConfigLoader.NormalizeScriptReferences(rawConfig, assembly);

		// Then
		Assert.Contains(Path.Combine(assemblyDir, "whim.dll"), normalized);
		Assert.Contains(Path.Combine(assemblyDir, "plugins", "Whim.Bar", "Whim.Bar.dll"), normalized);
		Assert.Contains(Path.Combine(assemblyDir, "plugins", "Whim.Yaml", "Whim.Yaml.dll"), normalized);
		Assert.DoesNotContain(staleInstallRoot, normalized, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void NormalizeScriptReferences_LeavesUnrelatedReferencesAlone()
	{
		// Given
		Assembly assembly = typeof(ConfigLoader).Assembly;
		string rawConfig = string.Join(
			Environment.NewLine,
			[
				"#r \"C:\\temp\\Some.Other.Library.dll\"",
				"using System;",
				"return DoConfig;",
			]
		);

		// When
		string normalized = ConfigLoader.NormalizeScriptReferences(rawConfig, assembly);

		// Then
		Assert.Equal(rawConfig, normalized);
	}
}