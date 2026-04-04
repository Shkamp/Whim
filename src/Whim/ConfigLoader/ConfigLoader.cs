using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

namespace Whim;

/// <summary>
/// Applies the user's config to the <see cref="IContext"/>.
/// </summary>
/// <param name="context">The <see cref="IContext"/> to operate on.</param>
public delegate void DoConfig(IContext context);

internal class ConfigLoader(IFileManager fileManager)
{
	private readonly IFileManager _fileManager = fileManager;

	private const string _scriptConfigFileName = "whim.config.csx";
	private const string _yamlConfigFileName = "whim.config.yaml";

	/// <summary>
	/// Read the given <paramref name="filename"/> from the assembly's resources and return it as a string.
	/// </summary>
	/// <param name="assembly"></param>
	/// <param name="filename"></param>
	/// <returns></returns>
	/// <exception cref="ConfigLoaderException"></exception>
	private static string ReadFile(Assembly assembly, string filename)
	{
		string templateName =
			assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(filename))
			?? throw new ConfigLoaderException($"Could not find file \"{filename}\" in assembly {assembly.FullName}");

		using Stream stream =
			assembly.GetManifestResourceStream(templateName)
			?? throw new ConfigLoaderException(
				$"Could not find manifest resource stream for \"{filename}\" in assembly {assembly.FullName}"
			);

		using StreamReader reader = new(stream);
		return reader.ReadToEnd();
	}

	/// <summary>
	/// Replace WHIM_PATH with the assembly's path.
	/// </summary>
	/// <returns>The modified raw config file.</returns>
	/// <exception cref="ConfigLoaderException"></exception>
	private static string ReplaceAssemblyPath(string rawConfig, Assembly assembly)
	{
		string? assemblyPath = Path.GetDirectoryName(assembly.Location);
		return assemblyPath == null
			? throw new ConfigLoaderException($"Could not find assembly path for assembly {assembly.FullName}")
			: rawConfig.Replace("WHIM_PATH", assemblyPath);
	}

	/// <summary>
	/// Rewrites any absolute <c>#r</c> paths that still point at an older Whim install so they
	/// resolve against the currently running assembly directory.
	/// </summary>
	/// <param name="rawConfig">The raw script contents.</param>
	/// <param name="assembly">The running Whim assembly.</param>
	/// <returns>The updated script contents.</returns>
	/// <exception cref="ConfigLoaderException"></exception>
	internal static string NormalizeScriptReferences(string rawConfig, Assembly assembly)
	{
		string? assemblyDir = Path.GetDirectoryName(assembly.Location);
		if (assemblyDir is null)
		{
			throw new ConfigLoaderException($"Could not find assembly path for assembly {assembly.FullName}");
		}

		string[] lines = rawConfig.Split(new[] { "\r\n", "\n", "\r" }, System.StringSplitOptions.None);
		bool changed = false;

		for (int i = 0; i < lines.Length; i++)
		{
			string normalizedLine = NormalizeScriptReferenceLine(lines[i], assemblyDir);
			if (!string.Equals(lines[i], normalizedLine, StringComparison.Ordinal))
			{
				lines[i] = normalizedLine;
				changed = true;
			}
		}

		return changed ? string.Join(System.Environment.NewLine, lines) : rawConfig;
	}

	private static string NormalizeScriptReferenceLine(string line, string assemblyDir)
	{
		string trimmedLine = line.TrimStart();
		if (!trimmedLine.StartsWith("#r", StringComparison.OrdinalIgnoreCase))
		{
			return line;
		}

		int firstQuote = line.IndexOf('"');
		int lastQuote = line.LastIndexOf('"');
		if (firstQuote < 0 || lastQuote <= firstQuote)
		{
			return line;
		}

		string referencePath = line[(firstQuote + 1)..lastQuote];
		string normalizedPath = NormalizeScriptReferencePath(referencePath, assemblyDir);
		if (string.Equals(referencePath, normalizedPath, StringComparison.OrdinalIgnoreCase))
		{
			return line;
		}

		return line[..(firstQuote + 1)] + normalizedPath + line[lastQuote..];
	}

	private static string NormalizeScriptReferencePath(string referencePath, string assemblyDir)
	{
		if (referencePath.EndsWith("whim.dll", StringComparison.OrdinalIgnoreCase))
		{
			return Path.Combine(assemblyDir, "whim.dll");
		}

		int pluginsIndex = referencePath.IndexOf("\\plugins\\", StringComparison.OrdinalIgnoreCase);
		if (pluginsIndex < 0)
		{
			pluginsIndex = referencePath.IndexOf("/plugins/", StringComparison.OrdinalIgnoreCase);
		}

		if (pluginsIndex >= 0)
		{
			string relativePath = referencePath[(pluginsIndex + 1)..];
			return Path.Combine(assemblyDir, relativePath);
		}

		return referencePath;
	}

	/// <summary>
	/// Creates a config based on the Whim template and saves it to the config file.
	/// This will throw if any null values are encountered.
	/// </summary>
	/// <param name="assembly"></param>
	/// <param name="filename"></param>
	/// <exception cref="ConfigLoaderException"></exception>
	private void CreateConfigFileIfNotExists(Assembly assembly, string filename)
	{
		string filePath = _fileManager.GetWhimFileDir(filename);
		if (_fileManager.FileExists(filePath))
		{
			return;
		}

		string template = ReadFile(assembly, filename);
		template = ReplaceAssemblyPath(template, assembly);
		_fileManager.WriteAllText(filePath, template);
	}

	/// <summary>
	/// Acquires and evaluates the user's config.
	/// </summary>
	/// <returns>The <see cref="IContext"/>.</returns>
	/// <exception cref="ConfigLoaderException"></exception>
	internal DoConfig LoadConfig()
	{
		// Ensure the Whim directory exists.
		_fileManager.EnsureDirExists(_fileManager.WhimDir);

		// Get the assembly.
		Assembly assembly =
			Assembly.GetAssembly(typeof(ConfigLoader))
			?? throw new ConfigLoaderException("Could not find assembly for ConfigLoader");

		// Create the config files if they don't exist.
		CreateConfigFileIfNotExists(assembly, _scriptConfigFileName);
		CreateConfigFileIfNotExists(assembly, _yamlConfigFileName);

		// Read the raw config file.
		string rawConfig = _fileManager.ReadAllText(_fileManager.GetWhimFileDir(_scriptConfigFileName));
		rawConfig = ReplaceAssemblyPath(rawConfig, assembly);
		rawConfig = NormalizeScriptReferences(rawConfig, assembly);

		// Evaluate the Whim config.
		ScriptOptions options = ScriptOptions.Default
			.AddReferences(assembly)
			.AddImports("System", "System.IO", "System.Linq", "Whim");

		try
		{
			object result = CSharpScript.EvaluateAsync(rawConfig, options).Result!;

			if (result is Delegate d)
			{
				var method = d.Method;
				// If the delegate matches the expected signature, create a DoConfig directly.
				if (method.GetParameters().Length == 1 &&
					typeof(IContext).IsAssignableFrom(method.GetParameters()[0].ParameterType))
				{
					if (method.ReturnType == typeof(void))
					{
						try
						{
							return (DoConfig)Delegate.CreateDelegate(typeof(DoConfig), d.Target, method);
						}
						catch
						{
							return new DoConfig(ctx => d.DynamicInvoke(ctx));
						}
					}
					// If the script returned an async delegate returning Task, wrap it.
					if (typeof(Task).IsAssignableFrom(method.ReturnType))
					{
						return new DoConfig(ctx =>
						{
							var t = (Task)d.DynamicInvoke(ctx)!;
							t.GetAwaiter().GetResult();
						});
					}
				}

				// Fallback: dynamic invoke wrapper
				return new DoConfig(ctx => d.DynamicInvoke(ctx));
			}
			else
			{
				throw new ConfigLoaderException("Config script did not return a delegate that can be used as DoConfig");
			}
		}
		catch (CompilationErrorException ex)
		{
			throw new ConfigLoaderException($"Error compiling config: {string.Join("\n", ex.Diagnostics)}", ex);
		}
	}
}
