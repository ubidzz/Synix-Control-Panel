// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

#:property PublishAot=false

using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

// The UI tests mutate process-wide language, theme and Windows Forms state.
// Keep xUnit serial in each process. Only these independent layout checks run
// outside the main suite, which includes every unlisted and newly added test.
(string Name, string[] Methods)[] layouts =
[
	("privacy", ["OperationalLayoutTests.PrivacyCardsFitTheirTextAndKeepRecoveryBesidePairingWhenThereIsRoom"]),
	("help-size", ["CompleteLanguageCoverageTests.TranslatedHelpHeadingsWrapAtTheSmallestWindowSize"]),
	("themes", ["AppearanceThemeTests.AppearancePickerFitsAndLanguageChangesPreserveIds"]),
	("help-language", ["CompleteLanguageCoverageTests.HelpWindowLocalizesArticlesAndSearchAndPreservesSelectionWhenLanguageChanges"]),
	("languages", ["AdditionalLanguageTests.LanguagePickerPreservesSelectionAndShowsDescriptionWithoutClipping",
		"ServerHistoryAndDashboardDisplayTests.EmptyHistoryMessagesExistInEveryInterfaceLanguage"]),
	("settings", ["OperationalLayoutTests.SettingsDescriptionsFitAtNarrowAndWideWidths",
		"OperationalLayoutTests.HistoryIsLocalizedSearchableAndKeepsUserValues",
		"OperationalLayoutTests.DashboardHistoryActionsAndBackupColumnFitWithoutStartingServices"])
];

try
{
	if (args.Length != 4)
		throw new ArgumentException("Expected dotnet path, test project, results directory and worker limit.");
	var clock = Stopwatch.StartNew();
	// Leave headroom for Visual Studio. More UI processes compete for Windows drawing resources.
	int limit = args[3].Equals("auto", StringComparison.OrdinalIgnoreCase)
		? Math.Clamp((int)Math.Min(Environment.ProcessorCount / 4, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (4L << 30)), 1, 3)
		: Math.Clamp(int.Parse(args[3]), 1, layouts.Length + 1);
	string folder = Path.Combine(args[2], $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
	Directory.CreateDirectory(folder);
	Console.WriteLine($"Synix will run up to {limit} test processes. Reports in {folder}");

	// Discover without any filter. Compare the complete list, including repeated
	// theory display names, with the results of just this invocation.
	string[] expected = await DiscoverTests();
	if (expected.Length == 0)
		throw new InvalidDataException("No publish tests were discovered.");

	const string prefix = "Synix_Control_Panel.Tests.";
	var discovered = expected.Select(name => name.Split('(', 2)[0]).ToHashSet(StringComparer.Ordinal);
	var groups = (limit == 1 ? [] : layouts)
		.Select(layout => (layout.Name, Methods: layout.Methods.Select(m => prefix + m).Where(discovered.Contains).ToArray()))
		.Where(group => group.Methods.Length > 0).ToArray();
	var separate = groups.SelectMany(group => group.Methods);
	var runs = groups.Select(group => (group.Name,
		Filter: string.Join("|", group.Methods.Select(method => "FullyQualifiedName=" + method)))).ToList();
	runs.Insert(0, ("main", string.Join("&", separate.Select(method => "FullyQualifiedName!=" + method))));
	Console.WriteLine($"Discovered {expected.Length} tests. Running {runs.Count} test group(s).");
	int failed = 0;
	await Parallel.ForEachAsync(runs, new ParallelOptions { MaxDegreeOfParallelism = limit }, async (run, _) =>
	{
		if (await RunTests(folder, run.Name, run.Filter) != 0)
		{
			Console.Error.WriteLine($"Synix test group {run.Name} failed.");
			Interlocked.Increment(ref failed);
		}
	});
	if (failed > 0)
		return 1;

	var results = runs.SelectMany(run => ReadReport(Path.Combine(folder, run.Name + ".trx"))).ToArray();
	if (!expected.Order(StringComparer.Ordinal).SequenceEqual(results.Select(r => r.Name).Order(StringComparer.Ordinal)))
		throw new InvalidDataException($"Test names or counts differ from discovery. Expected {expected.Length} results and found {results.Length}. Inspect {folder}.");
	int skipped = results.Count(r => r.Outcome == "NotExecuted");
	Console.WriteLine($"Verified all {results.Length} results in {clock.Elapsed:mm\\:ss}. Passed {results.Length - skipped}, skipped {skipped}.");
	return 0;
}
catch (Exception ex)
{
	Console.Error.WriteLine($"Synix publish tests stopped. {ex.Message}");
	return 1;
}

ProcessStartInfo TestCommand(params string[] options)
{
	var info = new ProcessStartInfo(args[0]) { CreateNoWindow = true, UseShellExecute = false };
	foreach (string arg in new[] { "test", args[1], "--configuration", "Release", "--no-build", "--nologo" }.Concat(options))
		info.ArgumentList.Add(arg);
	return info;
}

async Task<string[]> DiscoverTests()
{
	var info = TestCommand("--list-tests");
	info.RedirectStandardOutput = true;
	info.StandardOutputEncoding = Encoding.UTF8;
	info.Environment["DOTNET_CLI_FORCE_UTF8_ENCODING"] = "1";
	using var process = Process.Start(info)!;
	string listing = await process.StandardOutput.ReadToEndAsync();
	await process.WaitForExitAsync();
	if (process.ExitCode != 0)
		throw new InvalidOperationException("Test discovery failed. " + listing);
	// VSTest indents each case by four spaces in --list-tests output.
	return listing.Split(['\r', '\n']).Where(line => line.StartsWith("    ", StringComparison.Ordinal))
		.Select(line => line[4..]).ToArray();
}

async Task<int> RunTests(string folder, string name, string filter)
{
	var info = TestCommand("--logger", "console;verbosity=minimal", "--logger", $"trx;LogFileName={name}.trx", "--results-directory", folder);
	if (filter.Length > 0)
	{
		info.ArgumentList.Add("--filter");
		info.ArgumentList.Add(filter);
	}
	Console.WriteLine($"Running Synix test group {name}...");
	using var process = Process.Start(info)!;
	await process.WaitForExitAsync();
	return process.ExitCode;
}

static IEnumerable<(string Name, string Outcome)> ReadReport(string file)
{
	var root = XDocument.Load(file).Root!;
	XNamespace ns = root.Name.Namespace;
	foreach (var test in root.Element(ns + "Results")!.Elements(ns + "UnitTestResult"))
	{
		string outcome = test.Attribute("outcome")!.Value;
		if (outcome is not ("Passed" or "NotExecuted"))
			throw new InvalidDataException($"Unexpected test result {outcome} in {file}.");
		yield return (test.Attribute("testName")!.Value, outcome);
	}
}
