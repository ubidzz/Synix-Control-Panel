// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixEngine;
using System.Reflection.PortableExecutable;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class BuildDebuggingTests
{
	[Fact]
	public void SynixBuild_UsesSourceSymbolsOnlyForDebugConfiguration()
	{
		string assemblyPath = typeof(Core).Assembly.Location;
		using FileStream assembly = File.OpenRead(assemblyPath);
		using PEReader reader = new(assembly);
		bool containsSymbols = reader.ReadDebugDirectory()
			.Any(entry => entry.Type == DebugDirectoryEntryType.CodeView);
#if DEBUG
		Assert.True(containsSymbols, "Debug builds must support source breakpoints and stack traces.");
		Assert.True(File.Exists(Path.ChangeExtension(assemblyPath, ".pdb")));
#else
		Assert.False(containsSymbols, "Release packaging should keep its existing symbol-free output.");
#endif
	}
}
