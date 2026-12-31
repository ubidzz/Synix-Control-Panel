// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.UI.Configuration;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Synix_Control_Panel.SynixApp.UI.ServerSetup;
using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixEngine.Minecraft;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class MinecraftWorkspaceUiTests : IDisposable
{
	private readonly string _root = Path.Combine(Path.GetTempPath(), "SynixMinecraftUi-" + Guid.NewGuid().ToString("N"));
	private readonly string? _previousData = ModPackageManager.DataRootOverride;
	private readonly GameServer _server;
	public MinecraftWorkspaceUiTests()
	{
		_server = new() { Game = "Minecraft", ServerName = "Minecraft workspace fixture", InstallPath = Path.Combine(_root, "server"),
			Status = "Stopped", Port = 45011, QueryPort = 45012, GameMode = "Survival", WorldName = "world",
			GameVersion = "1.21.8", MinecraftLoader = "Fabric", MinecraftLoaderVersion = "0.16.14", RequiredJavaVersion = 21,
			EnableMinecraftManagementProtocol = false, RestartDays = [false, true, true, true, true, true, false] };
		Directory.CreateDirectory(Path.Combine(_server.InstallPath, "config"));
		File.WriteAllText(Path.Combine(_server.InstallPath, "server.properties"), "# fixture\nmax-players=20\nlevel-name=world");
		File.WriteAllText(Path.Combine(_server.InstallPath, "config", "fixture.toml"), "enabled=true");
		ModPackageManager.DataRootOverride = Path.Combine(_root, "history");
	}

	[Fact]
	public void LiveInstallationStatusStaysInTheMinecraftPanel() => WorkflowUiTest.Run(() =>
	{
		using var host = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000),
			ClientSize = new Size(1050, 680), ShowInTaskbar = false };
		var progress = new MinecraftSetupProgress(MinecraftAddOnText.Get("Installing", _server.ServerName)) { Dock = DockStyle.Fill };
		host.Controls.Add(progress);
		host.Show();
		using (var report = new MinecraftInstallProgress(_server, progress.Report, MinecraftAddOnText.Get("WritingServerSettings")))
		{
			var status = progress.Controls.Find("minecraftInstallStatus", true).Single();
			Assert.True(status.Visible);
			Assert.True(status.Height >= status.Font.Height * 2);
			Assert.Contains(_server.MinecraftLoader, status.Text);
			Assert.Contains(MinecraftAddOnText.Get("WritingServerSettings"), status.Text);
			Assert.True(status.Bottom <= progress.Controls.OfType<ProgressBar>().Single().Top);
		}
		host.Close();
	});

	[Fact]
	public void LargePackReviewKeepsAllRowsAndMeasuresOnlyTheVisibleFiles() => WorkflowUiTest.Run(() =>
	{
		var changes = Enumerable.Range(0, 5093).Select(i => new MinecraftFileChange($"mods/{i}.jar", "input", null, null)).ToArray();
		using var form = new MinecraftChangePreview(MinecraftControlCenter.TextFor("Checks"), changes, [], versions:
			new Dictionary<string, string> { ["mods/5092.jar"] = "1.0" });
		form.StartPosition = FormStartPosition.Manual;
		form.Location = new(-20000, -20000);
		form.Show();
		Application.DoEvents();
		var grid = Assert.IsType<DataGridView>(form.Controls.Find("minecraftChangePreviewGrid", true).Single());
		Assert.True(grid.VirtualMode);
		Assert.Equal(DataGridViewAutoSizeRowsMode.DisplayedCells, grid.AutoSizeRowsMode);
		Assert.Equal(changes.Length, grid.RowCount);
		grid.FirstDisplayedScrollingRowIndex = changes.Length - 1;
		Application.DoEvents();
		Assert.Equal("mods/5092.jar", grid.Rows[5092].Cells["File"].Value);
		Assert.Equal("1.0", grid.Rows[5092].Cells["Version"].Value);
		Assert.Equal(MinecraftControlCenter.TextFor("Add"), grid.Rows[5092].Cells["Change"].Value);
		form.Close();
	});

	[Fact]
	public void InstallerPublishesOnlyLatestActivityOnTheWindowThreadAndClearsItOnExit() => WorkflowUiTest.Run(() =>
	{
		var changes = new List<string?>();
		int window = Environment.CurrentManagedThreadId;
		using (var status = new MinecraftInstallProgress(_server, message =>
		{
			Assert.Equal(window, Environment.CurrentManagedThreadId);
			changes.Add(message);
		}))
		{
			Assert.Single(changes);
			var send = Task.Run(() =>
			{
				for (int i = 1; i <= 5093; ++i) status.Report($"file {i}");
				status.Report("finished 5093 files password=sensitive123");
			});
			WorkflowUiTest.WaitUntil(() => send.IsCompletedSuccessfully && changes[^1]!.Contains("finished 5093"));
			Assert.InRange(changes.Count, 2, 5);
			Assert.DoesNotContain("sensitive123", changes[^1]!);
			Assert.Contains(_server.MinecraftLoader, changes[^1]!);
		}
		Assert.Null(changes[^1]);
	});

	[Fact]
	public void MinecraftShortcutSitsBesideAddServer() => WorkflowUiTest.Run(() =>
	{
		var previous = LicenseManager.CurrentContext;
		try
		{
			LicenseManager.CurrentContext = new DesigntimeLicenseContext();
			using var dashboard = new SynixApp.UI.Dashboard.MainGUI();
			var shortcut = Assert.IsAssignableFrom<Button>(dashboard.Controls.Find("btnMinecraft", true).Single());
			var add = dashboard.Controls.Find("btnAddServer", true).Single();
			Assert.Same(add.Parent, shortcut.Parent);
			Assert.Equal(add.Top, shortcut.Top);
			Assert.True(shortcut.Right < add.Left);
			Assert.False(string.IsNullOrWhiteSpace(shortcut.AccessibleName));
		}
		finally { LicenseManager.CurrentContext = previous; }
	});

	[Fact]
	public void LegacyBedrockProfileKeepsItsEditionWhenEdited() => WorkflowUiTest.Run(() =>
	{
		_server.Game = "Minecraft Bedrock";
		_server.MinecraftEdition = "Java";
		using var editor = new MinecraftServerSetup(_server, automation: false);
		var general = Descendants(editor).OfType<MinecraftVersionPicker>().Single();
		Assert.True(general.IsMinecraftBedrockSelected);
		Assert.True(general.HasMinecraftLoaderSelection);
	});

	[Theory]
	[InlineData("Fabric", "AddOn")]
	[InlineData("NeoForge", "AddOn")]
	[InlineData("Paper", "AddOn")]
	[InlineData("Vanilla", "Data")]
	[InlineData("Bedrock", "Bedrock")]
	public void DashboardAddOnMenuOpensTheAppropriateLibraryDirectly(string runtime, string category) => WorkflowUiTest.Run(() =>
	{
		_server.ServerName = "Pine Valley";
		if (runtime == "Bedrock") _server.MinecraftEdition = runtime;
		else _server.MinecraftLoader = runtime;
		using var form = SynixApp.UI.Dashboard.MainGUI.CreateAddOnManager(_server);
		Assert.IsType<MinecraftControlPanel>(form);
		form.StartPosition = FormStartPosition.Manual;
		form.Location = new Point(-20000, -20000);
		form.Show();
		Application.DoEvents();
		var workspace = Descendants(form).OfType<MinecraftControlCenter>().Single();
		WorkflowUiTest.WaitUntil(() => !workspace.IsWorking);
		if (runtime == "Fabric") Capture(form, "minecraft-content-panel.png");
		var tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
		Assert.Equal("Mods", tabs.SelectedTab?.Name);
		Assert.True(form.Controls.Find("minecraftCategory" + category, true).Single().Visible);
		Assert.Equal(category == "AddOn", form.Controls.Find("minecraftImportDirectory", true).Single().Visible);
		form.Close();
	});

	[Fact]
	public void BedrockChoiceOpensBedrockSetupWithoutAJavaLoader() => WorkflowUiTest.Run(() =>
	{
		using var panel = new MinecraftControlPanel(createNew: true)
			{ StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) };
		panel.Show();
		Application.DoEvents();
		Assert.Single(panel.Controls.Find("synixWindowContent", true));
		var import = panel.Controls.Find("minecraftImportServer", true).Single();
		Assert.True(import.Visible && import.Bottom <= import.Parent!.ClientSize.Height);
		Capture(panel, "minecraft-create.png");
		((Button)panel.Controls.Find("pickBedrock", true).Single()).PerformClick();
		WorkflowUiTest.WaitUntil(() => Descendants(panel).OfType<MinecraftServerSetup>().Any());
		Application.DoEvents();
		var setup = Descendants(panel).OfType<MinecraftServerSetup>().Single();
		Assert.False(setup.TopLevel);
		Assert.DoesNotContain(Descendants(panel), c => c.GetType().Namespace == typeof(ServerSettingsGUI).Namespace);
		var page = Descendants(setup).OfType<MinecraftVersionPicker>().Single();
		Assert.True(page.IsMinecraftBedrockSelected);
		Assert.Empty(setup.Controls.Find("cmbGame", true));
		Assert.Empty(setup.Controls.Find("cmbMinecraftLoaderVersion", true));
		Assert.Empty(setup.Controls.Find("numRam", true));
		Assert.Empty(setup.Controls.Find("txtRconPassword", true));
		Assert.True(page.cmbGameVersion.Visible);
		Assert.True(page.HasMinecraftLoaderSelection);
		Assert.Equal("Official", page.MinecraftLoaderVersion);
		var port = (ModernSettingsNumericUpDown)setup.Controls.Find("numPort", true).Single();
		var ipv6 = (ModernSettingsNumericUpDown)setup.Controls.Find("numQueryPort", true).Single();
		Assert.Equal(ExistingServerImport.FindAvailablePort(19132, ServerRegistry.Servers), port.Value);
		Assert.NotEqual(port.Value, ipv6.Value);
		Assert.False(panel.Controls.Find("minecraftImportServer", true).Single().Enabled);
		Assert.Equal("Bedrock level", setup.Controls.Find("minecraftWorld", true).Single().Text);
		setup.Controls.Find("txtName", true).Single().Text = "Pine Valley";
		Capture(panel, "minecraft-bedrock-setup.png");
		((Button)setup.Controls.Find("btnSave", true).Single()).PerformClick();
		Assert.True(port.Visible);
		Capture(panel, "minecraft-bedrock-world.png");
		((Button)setup.Controls.Find("minecraftStepAutomation", true).Single()).PerformClick();
		Capture(panel, "minecraft-automation.png");
		((Button)setup.Controls.Find("minecraftStepDiscord", true).Single()).PerformClick();
		Capture(panel, "minecraft-discord.png");
		setup.Controls.Find("txtInstallPath", true).Single().Text = Path.Combine(_root, "bedrock");
		var ports = ServerSetupTestPorts.FindAvailablePair();
		((ModernSettingsNumericUpDown)setup.Controls.Find("numPort", true).Single()).Value = ports.Game;
		((ModernSettingsNumericUpDown)setup.Controls.Find("numQueryPort", true).Single()).Value = ports.Query;
		((Button)setup.Controls.Find("minecraftStepReview", true).Single()).PerformClick();
		Application.DoEvents();
		var submit = (Button)setup.Controls.Find("btnSave", true).Single();
		Assert.True(submit.Enabled, setup.Controls.Find("lblFooterStatus", true).Single().Text);
		Assert.Equal(MinecraftAddOnText.Get("InstallServer"), submit.Text);
		Assert.True(setup.Controls.Find("minecraftReviewPage", true).Single().Visible);
		Capture(panel, "minecraft-review.png");
		((Button)panel.Controls.Find("btnCancel", true).Single()).PerformClick();
		WorkflowUiTest.WaitUntil(() => panel.Controls.Find("pickBedrock", true).Length == 1);
		Assert.Null(setup.NewServer);
		panel.Close();
	});

	[Fact]
	public void JavaSetupRequiresCompatibleBuildAndEmptyFolderAndRollsBackFailedSave() => WorkflowUiTest.Run(() =>
	{
		int saves = 0;
		using var editor = new MinecraftServerSetup("NeoForge")
		{
			StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000),
			SaveRegistry = () => { saves++; return false; },
			LoadVersions = picker =>
			{
				picker.cmbGameVersion.SelectedIndex = picker.cmbGameVersion.Items.Add("1.21.1");
				picker.ApplyMinecraftBuilds("1.21.1", "NeoForge", new("1.21.1", "", "", 0, 21), ["21.1.269"], null);
				return Task.CompletedTask;
			}
		};
		editor.Show();
		Application.DoEvents();
		Control Field(string name) => editor.Controls.Find(name, true).Single();
		void Review() => ((Button)Field("minecraftStepReview")).PerformClick();
		var submit = (Button)Field("btnSave");
		Field("txtName").Text = "Summit Valley";
		Assert.False(submit.Enabled);
		Review();
		Assert.True(Field("minecraftServerPage").Visible);
		((ComboBox)Field("cmbMinecraftLoaderVersion")).SelectedItem = "21.1.269";
		Assert.True(submit.Enabled, Field("lblFooterStatus").Text);
		Capture(editor, "minecraft-java-setup.png");
		Field("txtInstallPath").Text = _server.InstallPath;
		Review();
		Assert.Equal(MinecraftAddOnText.Get("FolderOccupied"), Field("lblFooterStatus").Text);
		Field("txtInstallPath").Text = Path.Combine(_root, "java");
		var ports = ServerSetupTestPorts.FindAvailablePair();
		((ModernSettingsNumericUpDown)Field("numPort")).Value = ports.Game;
		((ModernSettingsNumericUpDown)Field("numQueryPort")).Value = ports.Game;
		((CheckBox)Field("chkEnableRcon")).Checked = true;
		((ModernSettingsNumericUpDown)Field("numRconPort")).Value = ports.Game;
		Review();
		Assert.True(Field("minecraftWorldPage").Visible);
		Assert.Equal(MinecraftAddOnText.Get("SamePorts"), Field("lblFooterStatus").Text);
		((ModernSettingsNumericUpDown)Field("numRconPort")).Value = ports.Query;
		Assert.Equal(MinecraftAddOnText.Get("NeedPassword"), Field("lblFooterStatus").Text);
		((CheckBox)Field("chkEnableRcon")).Checked = false;
		Assert.Equal(MinecraftAddOnText.Get("SetupReady"), Field("lblFooterStatus").Text);
		Capture(editor, "minecraft-java-world.png");
		Review();
		Assert.True(Field("minecraftReviewPage").Visible, Field("lblFooterStatus").Text);
		Assert.Equal("NeoForge", Field("reviewSoftwareLabel").Text);
		Assert.Equal("1.21.1", Field("reviewReleaseLabel").Text);
		Assert.Equal("21.1.269", Field("reviewBuildLabel").Text);
		Assert.Equal("21", Field("reviewJavaLabel").Text);
		Capture(editor, "minecraft-java-review.png");
		Assert.Equal(0, saves);
		submit.PerformClick();
		Assert.Equal(1, saves);
		Assert.Null(editor.NewServer);
		Assert.DoesNotContain(ServerRegistry.Servers, s => s.InstallPath == Field("txtInstallPath").Text);
		Assert.False(Directory.Exists(Field("txtInstallPath").Text));
		editor.Close();
	});

	[Fact]
	public void InstallKeepsOneProfileAndShowsProgressUntilTheSelectedServerIsReady() => WorkflowUiTest.Run(() =>
	{
		var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var installs = new List<GameServer>();
		int writes = 0;
		using var panel = new MinecraftControlPanel(createNew: true)
		{
			StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000),
			InstallAsync = (server, report) =>
			{
				installs.Add(server);
				report("Installing Bedrock");
				return completion.Task;
			}
		};
		panel.Show();
		Application.DoEvents();
		((Button)panel.Controls.Find("pickBedrock", true).Single()).PerformClick();
		WorkflowUiTest.WaitUntil(() => Descendants(panel).OfType<MinecraftServerSetup>().Any());
		Application.DoEvents();
		var setup = Descendants(panel).OfType<MinecraftServerSetup>().Single();
		setup.SaveRegistry = () => { writes++; return true; };
		try
		{
			var ports = ServerSetupTestPorts.FindAvailablePair();
			((ModernSettingsNumericUpDown)setup.Controls.Find("numPort", true).Single()).Value = ports.Game;
			((ModernSettingsNumericUpDown)setup.Controls.Find("numQueryPort", true).Single()).Value = ports.Query;
			setup.Controls.Find("txtName", true).Single().Text = "Bedrock test";
			setup.Controls.Find("txtInstallPath", true).Single().Text = Path.Combine(_root, "bedrock");
			((Button)setup.Controls.Find("minecraftStepReview", true).Single()).PerformClick();
			Assert.Equal(0, writes);
			var submit = (Button)setup.Controls.Find("btnSave", true).Single();
			Assert.True(submit.Enabled, setup.Controls.Find("lblFooterStatus", true).Single().Text);
			submit.PerformClick();
			WorkflowUiTest.WaitUntil(() => installs.Count > 0);
			var saved = Assert.Single(installs);
			Assert.Equal(1, writes);
			Assert.Same(setup.NewServer, saved);
			Assert.Contains(saved, ServerRegistry.Servers);
			Assert.Equal("Bedrock", saved.MinecraftEdition);
			Assert.Equal(ports.Game, saved.Port);
			Assert.Equal("Installing Bedrock", panel.Controls.Find("minecraftInstallStatus", true).Single().Text);
			panel.Close();
			Assert.False(panel.IsDisposed);
			completion.SetResult(true);
			WorkflowUiTest.WaitUntil(() => Descendants(panel).OfType<MinecraftControlCenter>().Any());
			Assert.Equal(saved.ServerName, panel.Controls.Find("minecraftServers", true).Single().Text);
			Assert.Empty(panel.Controls.Find("minecraftInstallStatus", true));
			Assert.Single(installs);
			panel.Close();
		}
		finally
		{
			completion.TrySetResult(true);
			if (setup.NewServer != null) ServerRegistry.Servers.Remove(setup.NewServer);
		}
	});

	[Fact]
	public void OtherGameSetupCannotCreateOrEditMinecraft() => WorkflowUiTest.Run(() =>
	{
		using var setup = new ServerSettingsGUI();
		var page = Descendants(setup).OfType<ServerSettingsGeneralPage>().Single();
		Assert.DoesNotContain(page.cmbGame.Items.Cast<string>(), GameDatabase.IsMinecraft);
		Assert.Contains("Valheim", page.cmbGame.Items.Cast<string>());
		Assert.Throws<ArgumentException>(() => new ServerSettingsGUI(_server));
		Assert.Throws<ArgumentException>(() => new MinecraftControlPanel(new GameServer { Game = "Valheim" }));
	});

	[Fact]
	public void MinecraftPanelShowsOnlyMinecraftServersAndCanReturnFromNewServer() => WorkflowUiTest.Run(() =>
	{
		var other = new GameServer { Game = "Valheim", ServerName = "Other game" };
		_server.ServerName = "Pine Valley";
		var second = new GameServer { Game = "Minecraft", ServerName = "Second Minecraft server",
			Status = "Stopped", InstallPath = Directory.CreateDirectory(Path.Combine(_root, "another")).FullName };
		ServerRegistry.Servers.Add(other);
		ServerRegistry.Servers.Add(second);
		try
		{
			using var panel = new MinecraftControlPanel(_server)
				{ StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) };
			panel.Show();
			var selector = (ComboBox)panel.Controls.Find("minecraftServers", true).Single();
			var create = (Button)panel.Controls.Find("minecraftNewServer", true).Single();
			WorkflowUiTest.WaitUntil(() => create.Enabled);
			Assert.Equal(_server.ServerName, selector.Text);
			Assert.Contains(second.ServerName, selector.Items.Cast<object>().Select(i => i.ToString()));
			Assert.DoesNotContain(other.ServerName, selector.Items.Cast<object>().Select(i => i.ToString()));
			Assert.Single(panel.Controls.Find("synixWindowContent", true));
			Assert.True(create.Bottom <= create.Parent!.ClientSize.Height);
			Capture(panel, "minecraft-servers.png");
			selector.SelectedIndex = selector.FindStringExact(second.ServerName);
			WorkflowUiTest.Invoke(selector, "OnSelectionChangeCommitted", EventArgs.Empty);
			Application.DoEvents();
			Assert.Equal(second.ServerName, panel.Controls.Find("minecraftServerTitle", true).Single().Text);
			create.PerformClick();
			Application.DoEvents();
			Assert.True(panel.Controls.Find("pickNeoForge", true).Single().Visible);
			((Button)panel.Controls.Find("cancelMinecraftChoice", true).Single()).PerformClick();
			WorkflowUiTest.WaitUntil(() => selector.Visible && create.Enabled);
			Assert.Equal(second.ServerName, selector.Text);
			panel.Close();
		}
		finally
		{
			ServerRegistry.Servers.Remove(second);
			ServerRegistry.Servers.Remove(other);
		}
	});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MinecraftImportsAreSeparatedEvenForMixedFolders(bool minecraftOnly) => WorkflowUiTest.Run(() =>
	{
		var game = GameDatabase.GetGame("Valheim")!;
		foreach (var file in new[] { "Start.bat", "bedrock_server.exe", game.ExeName })
			File.WriteAllText(Path.Combine(_server.InstallPath, file), "fixture");
		using Form import = minecraftOnly ? new MinecraftImportPage() : new SynixApp.UI.Onboarding.ExistingServerImportWizard();
		import.Controls.Find("importServerFolder", true).Single().Text = _server.InstallPath;
		var games = (ComboBox)import.Controls.Find("importDetectedGame", true).Single();
		string[] choices = games.Items.Cast<string>().ToArray();
		if (minecraftOnly)
		{
			Assert.Equal(2, choices.Length);
			Assert.Contains("Minecraft Java", choices);
			Assert.Contains("Minecraft Bedrock", choices);
		}
		else
		{
			Assert.Contains("Valheim", choices);
			Assert.DoesNotContain(choices, name => name.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase));
		}
	});

	[Fact]
	public void ImportFromMinecraftPanelReturnsToPickerWithoutGenericSetup() => WorkflowUiTest.Run(() =>
	{
		using var panel = new MinecraftControlPanel(createNew: true)
			{ StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) };
		panel.Show();
		((Button)panel.Controls.Find("minecraftImportServer", true).Single()).PerformClick();
		Assert.Single(Descendants(panel).OfType<MinecraftImportPage>());
		Assert.Empty(Descendants(panel).OfType<SynixApp.UI.Onboarding.ExistingServerImportWizard>());
		((Button)panel.Controls.Find("btnCancel", true).Single()).PerformClick();
		WorkflowUiTest.WaitUntil(() => panel.Controls.Find("pickBedrock", true).Length == 1);
		panel.Close();
	});

	[Theory]
	[InlineData("Start.bat", "Java", "query.port", 25565, 25565)]
	[InlineData("bedrock_server.exe", "Bedrock", "server-portv6", 19142, 19143)]
	public void MinecraftImportReadsPortsAndWorldWithoutChangingFiles(string executable, string edition,
		string secondary, int first, int second) => WorkflowUiTest.Run(() =>
	{
		File.WriteAllText(Path.Combine(_server.InstallPath, executable), "fixture");
		string properties = Path.Combine(_server.InstallPath, "server.properties");
		string contents = $"level-name=Valley\nserver-port={first}\n{secondary}={second}\nmax-players=23\n";
		File.WriteAllText(properties, contents);
		GameServer? profile = null;
		using var import = new MinecraftImportPage
		{
			StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ClientSize = new Size(1120, 660),
			Register = server => { profile = server; return Task.CompletedTask; }
		};
		import.Show();
		import.Controls.Find("importServerFolder", true).Single().Text = _server.InstallPath;
		Assert.Equal(first, ((ModernSettingsNumericUpDown)import.Controls.Find("importGamePort", true).Single()).Value);
		Assert.Equal(second, ((ModernSettingsNumericUpDown)import.Controls.Find("importOtherPort", true).Single()).Value);
		Assert.False(import.Controls.Find("importOtherPort", true).Single().Enabled);
		Capture(import, "minecraft-import-" + edition + ".png");
		((Button)import.Controls.Find("minecraftConfirmImport", true).Single()).PerformClick();
		Assert.NotNull(profile);
		Assert.Equal(edition, profile.MinecraftEdition);
		Assert.Equal("Valley", profile.WorldName);
		Assert.Equal(23, profile.MaxPlayers);
		Assert.Equal(first, profile.Port);
		Assert.Equal(second, profile.QueryPort);
		Assert.True(profile.PreserveImportedConfiguration);
		Assert.Equal(contents, File.ReadAllText(properties));
	});

	[Theory]
	[InlineData("Overview", "Setup", "minecraftServerPage")]
	[InlineData("Settings", "Setup", "minecraftServerPage")]
	[InlineData("Schedules", "EditSchedule", "minecraftAutomationPage")]
	public void ExistingServerEditsStayInMinecraftAndReturnToTheSamePage(string page, string action, string section) => WorkflowUiTest.Run(() =>
	{
		_server.InstallPath = Directory.CreateDirectory(Path.Combine(_root, "bedrock")).FullName;
		_server.MinecraftEdition = "Bedrock";
		_server.GameVersion = "latest";
		using var panel = new MinecraftControlPanel(_server)
			{ StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) };
		panel.Show();
		Application.DoEvents();
		var create = (Button)panel.Controls.Find("minecraftNewServer", true).Single();
		WorkflowUiTest.WaitUntil(() => create.Enabled);
		((Button)panel.Controls.Find("minecraftNav" + page, true).Single()).PerformClick();
		WorkflowUiTest.WaitUntil(() => create.Enabled);
		var setupButton = (Button)panel.Controls.Find("minecraft" + action, true).Single(c => c.Visible);
		Assert.Equal(page, Descendants(panel).OfType<MinecraftControlCenter>().Single().CurrentPage);
		Assert.True(setupButton.Enabled && setupButton.CanSelect);
		setupButton.PerformClick();
		Application.DoEvents();
		Capture(panel, "minecraft-edit-" + page + ".png");
		WorkflowUiTest.WaitUntil(() => panel.Controls.Find(section, true).Any(c => c.Visible));
		Assert.Empty(Descendants(panel).OfType<ServerSettingsGUI>());
		var editor = Descendants(panel).OfType<MinecraftServerSetup>().Single();
		Assert.Equal(_server.ServerName, editor.Controls.Find("txtName", true).Single().Text);
		((Button)editor.Controls.Find("btnCancel", true).Single()).PerformClick();
		WorkflowUiTest.WaitUntil(() => create.Visible && create.Enabled);
		Assert.Equal(page, Descendants(panel).OfType<MinecraftControlCenter>().Single().CurrentPage);
		panel.Close();
	});

	[Fact]
	public void EveryJavaChoicePreselectsItsOwnLoaderBeforeLoadingBuilds() => WorkflowUiTest.Run(() =>
	{
		foreach (string loader in MinecraftMetadataService.JavaLoaders)
		{
			using var editor = new MinecraftServerSetup(loader);
			var general = Descendants(editor).OfType<MinecraftVersionPicker>().Single();
			Assert.Equal("Java", general.MinecraftEdition);
			Assert.Equal(loader, general.SelectedRuntime);
			Assert.Empty(editor.Controls.Find("cmbGame", true));
			if (loader != "Vanilla") Assert.False(general.HasMinecraftLoaderSelection);
		}
	});

	[Fact]
	public void MinecraftEntryAndEachRuntimeAreSelectable() => WorkflowUiTest.Run(() =>
	{
		using var start = new SynixApp.UI.Onboarding.AddServerChoiceDialog();
		start.StartPosition = FormStartPosition.Manual;
		start.Location = new Point(-20000, -20000);
		start.Show();
		Application.DoEvents();
		Capture(start, "minecraft-start.png");
		Assert.DoesNotContain(Descendants(start), c => c.Text.Contains("Minecraft", StringComparison.OrdinalIgnoreCase));
		Assert.Equal(3, Descendants(start).OfType<ModernSettingsCard>().Count());
		Assert.DoesNotContain(GameDatabase.GeneralSetupGames, game => GameDatabase.IsMinecraft(game.Game));
		Assert.Equal(GameDatabase.GetGameList().Count(game => !GameDatabase.IsMinecraft(game.Game)), GameDatabase.GeneralSetupGames.Count());
		start.Close();

		using var choose = new MinecraftRuntimeChoiceDialog();
		choose.StartPosition = FormStartPosition.Manual;
		choose.Location = new Point(-20000, -20000);
		choose.Show();
		Application.DoEvents();
		foreach (string runtime in MinecraftMetadataService.JavaLoaders.Append("Bedrock"))
		{
			var button = Assert.IsAssignableFrom<Button>(choose.Controls.Find("pick" + runtime, true).Single());
			Assert.True(button.Visible && button.Enabled);
			Assert.NotEqual("Why" + runtime, button.AccessibleDescription);
		}
		Capture(choose, "minecraft-picker.png");
		((Button)choose.Controls.Find("pickNeoForge", true).Single()).PerformClick();
		Assert.Equal("NeoForge", choose.Choice);
		Assert.Equal(DialogResult.OK, choose.DialogResult);
		choose.Close();
	});

	[Theory]
	[InlineData("Fabric", "AddOn", true)]
	[InlineData("Vanilla", "Data", true)]
	[InlineData("Folia", "AddOn", true)]
	[InlineData("Bedrock", "Bedrock", false)]
	public void LibraryActionsFollowTheSelectedRuntime(string runtime, string initial, bool canBrowse) => WorkflowUiTest.Run(() =>
	{
		if (runtime == "Bedrock") _server.MinecraftEdition = runtime;
		else _server.MinecraftLoader = runtime;
		using MinecraftControlCenter form = new(_server);
		form.StartPosition = FormStartPosition.Manual;
		form.Location = new Point(-20000, -20000);
		form.Show();
		WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
		form.Size = form.MinimumSize;
		Application.DoEvents();
		Button Find(string name) => Assert.IsAssignableFrom<Button>(form.Controls.Find("minecraft" + name, true).Single());
		if (runtime == "Fabric") Capture(form, "minecraft-home-small.png");
		Find("GoMods").PerformClick();
		WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
		Application.DoEvents();
		Assert.True(Find("Category" + initial).Enabled);
		Assert.True(((ModernSettingsButton)Find("Category" + initial)).UseAccentStyle);
		Assert.Equal(canBrowse, Find("Catalog").Visible);
		Assert.Equal(!ModSecurityScanner.IsCurrentProcessElevated(), Find("ImportPack").Enabled);
		Assert.Equal(runtime == "Fabric", form.Controls.Find("minecraftCategoryModpack", true).Length == 1);
		Capture(form, "minecraft-library-" + runtime + ".png");
		if (runtime != "Bedrock")
		{
			Find("CategoryShader").PerformClick();
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			Assert.False(Find("ContentToggle").Visible);
			Assert.True(((ModernSettingsButton)Find("CategoryShader")).UseAccentStyle);
		}
		form.Close();
	});

	[Fact]
	public void OfferingAServerResourcePackRequiresAStoppedServerAndALink() => WorkflowUiTest.Run(() =>
	{
		foreach (bool stopped in new[] { true, false })
		{
			using var form = new MinecraftResourceDestination(null, stopped);
			form.StartPosition = FormStartPosition.Manual;
			form.Location = new Point(-20000, -20000);
			form.Show();
			Application.DoEvents();
			var button = (Button)form.Controls.Find("minecraftSharePack", true).Single();
			var link = form.Controls.Find("minecraftPackUrl", true).Single();
			Assert.False(button.Enabled);
			link.Text = "https://example.org/assets.zip";
			Assert.Equal(stopped, button.Enabled);
			if (stopped)
			{
				Capture(form, "minecraft-destination.png");
				button.PerformClick();
				Assert.False(form.Required);
				Assert.Equal(link.Text, form.Offer?.AbsoluteUri);
			}
			else
			{
				((Button)form.Controls.Find("minecraftUseClient", true).Single()).PerformClick();
				Assert.Null(form.Offer);
			}
			form.Close();
		}
	});

	[Fact]
	public void AllWorkspacePagesRenderAndExposeRealWorkflows() => WorkflowUiTest.Run(() =>
	{
		using MinecraftControlCenter form = new(_server);
		form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000);
		form.Show();
		WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
		TabControl tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
		Assert.Equal(new[] { "Overview", "Console", "Players", "Settings", "Worlds", "Mods", "Backups", "Schedules", "Recovery", "Diagnostics" },
			tabs.TabPages.Cast<TabPage>().Select(page => page.Name));
		Assert.Equal(10, Descendants(form).Count(control => control.Name.StartsWith("minecraftNav", StringComparison.Ordinal)));
		foreach (TabPage page in tabs.TabPages)
		{
			tabs.SelectedTab = page;
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			Assert.NotEmpty(page.Controls.Cast<Control>());
			form.Update();
			Capture(form, "minecraft-" + page.Name + ".png");
		}
		tabs.SelectedTab = tabs.TabPages["Settings"];
		WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
		DataGridView settings = Assert.IsType<DataGridView>(form.Controls.Find("minecraftSettingsGrid", true).Single());
		Assert.Equal(2, settings.Rows.Count);
		Assert.Contains(settings.Rows.Cast<DataGridViewRow>(), row => row.Cells[0].Value?.ToString() == Path.Combine("config", "fixture.toml"));
		form.Size = form.MinimumSize;
		Application.DoEvents();
		form.Update();
		Assert.True(tabs.ClientSize.Width > 650);
		Assert.Equal(tabs.ClientSize, tabs.SelectedTab!.Size);
		Capture(form, "minecraft-settings-minimum.png");
		form.Close();
	});

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public void ConsoleWrapsLongMessagesAndPreservesBufferedAndLiveLineBreaks(bool embedded, bool dark) => WorkflowUiTest.Run(() =>
	{
		bool beforeTheme = ThemeManager.IsDarkMode;
		try
		{
			ThemeManager.Initialize(dark);
			string longMessage = "[main/INFO] ModLauncher running: args [" +
				string.Join(" ", Enumerable.Range(0, 45).Select(index => $"--exampleArgument{index}=value{index}")) + "]";
			MinecraftConsoleHub.Publish(_server, longMessage, false);
			MinecraftConsoleHub.Publish(_server, "[Server thread/INFO] Preparing spawn area", false);
			using Form form = embedded ? new MinecraftControlCenter(_server) : new MinecraftConsoleDialog(_server);
			form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			if (embedded)
			{
				TabControl tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
				tabs.SelectedTab = tabs.TabPages["Console"];
				WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			}
			RichTextBox output = Descendants(form).OfType<RichTextBox>().Single();
			ThemeManager.Apply(form); Application.DoEvents(); form.Update();
			Assert.True(output.Multiline);
			Assert.True(output.ReadOnly);
			Assert.True(output.WordWrap, "Long console messages must wrap within the output box.");
			Assert.Equal(RichTextBoxScrollBars.Vertical, output.ScrollBars);
			Assert.Equal(longMessage, output.Lines[0][11..]);
			Assert.Equal("[Server thread/INFO] Preparing spawn area", output.Lines[1][11..]);
			int messageStart = output.Text.IndexOf(longMessage, StringComparison.Ordinal);
			int VisualLineCount() => output.GetLineFromCharIndex(messageStart + longMessage.Length - 1) - output.GetLineFromCharIndex(messageStart);
			int wideLines = VisualLineCount();
			Assert.True(wideLines > 0, "The native text control must actually display the long message on multiple lines.");
			string beforeResize = output.Text;
			int beforeWidth = output.Width;
			form.Size = form.MinimumSize;
			Application.DoEvents(); form.Update();
			Assert.True(output.Width < beforeWidth);
			Assert.True(VisualLineCount() > wideLines, "Console wrapping must follow the available width when resized.");
			Assert.Equal(beforeResize, output.Text);
			WorkflowUiTest.Pump(Task.Run(() =>
			{
				MinecraftConsoleHub.Publish(_server,
					"first error\r\n    at Example.Start()\n\nCaused by: test failure\r    at Example.Run()\r\nrcon.password=fixture-only-secret\r\n", true);
				MinecraftConsoleHub.Publish(_server, "Following log entry", false);
			}));
			WorkflowUiTest.WaitUntil(() => output.Text.Contains("Following log entry", StringComparison.Ordinal));
			string displayed = output.Text.ReplaceLineEndings("\n");
			Assert.Contains("first error\n    at Example.Start()\n\nCaused by: test failure\n    at Example.Run()\nrcon.password=" + SecretRedactor.Removed + "\n[", displayed);
			Assert.DoesNotContain("fixture-only-secret", displayed);
			Assert.Equal(1, displayed.Split("Following log entry", StringSplitOptions.None).Length - 1);
			output.Select(output.Text.IndexOf("first error", StringComparison.Ordinal), "first error".Length);
			Assert.Equal(SettingsPalette.Danger, output.SelectionColor);
			output.Select(output.Text.IndexOf("Following log entry", StringComparison.Ordinal), "Following log entry".Length);
			Assert.Equal(SettingsPalette.PrimaryText, output.SelectionColor);
			output.Select(0, 0); output.ScrollToCaret();
			Capture(form, "minecraft-console-wrapped-" + embedded + "-" + dark + ".png"); form.Close();
		}
		finally { ThemeManager.Initialize(beforeTheme); }
	});

	[Theory]
	[InlineData("\r\n")]
	[InlineData("\n")]
	public void ConsolePreservesLineBreaksWhenLoadingTheRecentLog(string newline) => WorkflowUiTest.Run(() =>
	{
		Directory.CreateDirectory(Path.Combine(_server.InstallPath, "logs"));
		File.WriteAllText(Path.Combine(_server.InstallPath, "logs", "latest.log"),
			"[main/INFO] First saved entry" + newline + "[main/ERROR] Second saved entry");
		using MinecraftConsoleDialog form = new(_server);
		form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
		RichTextBox output = Descendants(form).OfType<RichTextBox>().Single();
		WorkflowUiTest.WaitUntil(() => output.Text.Contains("Second saved entry", StringComparison.Ordinal));
		string[] lines = output.Text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
		Assert.Equal(2, lines.Length);
		Assert.EndsWith("[main/INFO] First saved entry", lines[0]);
		Assert.EndsWith("[main/ERROR] Second saved entry", lines[1]);
		form.Close();
	});

	[Fact]
	public void BusyWorkspacePreventsDuplicateActionsTabSwitchesAndClosing() => WorkflowUiTest.Run(() =>
	{
		using MinecraftControlCenter form = new(_server);
		TabControl tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
		TabPage selected = tabs.SelectedTab!;
		TaskCompletionSource pending = new();
		Task run = (Task)WorkflowUiTest.Invoke(form, "RunAsync", (Func<Task>)(() => pending.Task), false)!;
		Assert.True(form.UseWaitCursor);
		bool repeated = false;
		WorkflowUiTest.Pump((Task)WorkflowUiTest.Invoke(form, "RunAsync", (Func<Task>)(() => { repeated = true; return Task.CompletedTask; }), false)!);
		Assert.False(repeated);
		TabControlCancelEventArgs selecting = new(tabs.TabPages["Settings"], 3, false, TabControlAction.Selecting);
		typeof(TabControl).GetMethod("OnSelecting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(tabs, [selecting]);
		Assert.True(selecting.Cancel);
		FormClosingEventArgs closing = new(CloseReason.UserClosing, false);
		WorkflowUiTest.Invoke(form, "OnFormClosing", closing);
		Assert.True(closing.Cancel);
		pending.SetResult();
		WorkflowUiTest.Pump(run);
		Assert.False(form.UseWaitCursor);
	});

	[Theory]
	[InlineData("success")]
	[InlineData("cancelled")]
	[InlineData("failure")]
	public void PendingWorkspaceActionCanFinishAfterDisposal(string outcome) => WorkflowUiTest.Run(() =>
	{
		using MinecraftControlCenter form = new(_server);
		TaskCompletionSource pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task run = (Task)WorkflowUiTest.Invoke(form, "RunAsync", (Func<Task>)(() => pending.Task), true)!;
		Assert.False(run.IsCompleted);
		form.Dispose();
		Assert.True(form.IsDisposed);
		if (outcome == "failure") pending.SetException(new IOException("Fixture refresh failed."));
		else if (outcome == "cancelled") pending.SetCanceled();
		else pending.SetResult();
		WorkflowUiTest.Pump(run);
		Assert.False(form.IsHandleCreated);
		bool startedAfterDisposal = false;
		WorkflowUiTest.Pump((Task)WorkflowUiTest.Invoke(form, "RunAsync", (Func<Task>)(() =>
			{ startedAfterDisposal = true; return Task.CompletedTask; }), false)!);
		Assert.False(startedAfterDisposal);
	});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void PreviewRequiresExplicitCompatibleChanges(bool compatible) => WorkflowUiTest.Run(() =>
	{
		using MinecraftChangePreview form = new("Change preview", [new("mods/example.jar", "fixture", "hash", null)],
			["Compatibility checks are guidance, not a safety guarantee."], compatible);
		Control apply = form.Controls.Find("minecraftApplyChanges", true).Single();
		Assert.Equal(compatible, apply.Enabled);
		Assert.Equal(DialogResult.None, form.DialogResult);
		form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
		form.Update(); Capture(form, "minecraft-preview-" + compatible + ".png"); form.Close();
	});

	[Fact]
	public void BedrockPlayerActionsDoNotOfferJavaOnlyBans() => WorkflowUiTest.Run(() =>
	{
		_server.MinecraftEdition = "Bedrock";
		using MinecraftControlCenter form = new(_server);
		ModernSettingsComboBox actions = Assert.IsType<ModernSettingsComboBox>(form.Controls.Find("minecraftPlayerAction", true).Single());
		Assert.Equal(5, actions.Items.Count);
		Assert.Equal("op \"Xbox Player\"", MinecraftControlCenter.BuildPlayerCommand(_server, "Xbox Player", "Operator"));
	});

	[Fact]
	public void FileEditorOpensTomlWithoutPretendingItIsIni() => WorkflowUiTest.Run(() =>
	{
		using MinecraftTextEditor form = new(_server, "config/fixture.toml");
		Assert.Contains("fixture.toml", form.Text);
		Assert.Contains(Descendants(form).OfType<TextBox>(), box => box.Multiline && box.Text == "enabled=true");
		Assert.Equal(SettingsPalette.Window, form.BackColor);
		TextBox text = Assert.IsType<TextBox>(form.Controls.Find("minecraftFileText", true).Single());
		Assert.Equal(BorderStyle.None, text.BorderStyle);
		Assert.IsType<ModernSettingsCard>(text.Parent);
		form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
		form.Update(); Capture(form, "minecraft-file-editor.png"); form.Close();
	});

	[Fact]
	public void StructuredEditorSaveUpdatesTheSynixEntry() => WorkflowUiTest.Run(() =>
	{
		string path = Path.Combine(_server.InstallPath, "server.properties");
		using ServerConfig editor = new(path, ConfigFormat.StandardINI, _server);
		int saves = 0;
		editor.PersistServerChanges = () => { saves++; return true; };
		WorkflowUiTest.Invoke(editor, "LoadConfiguration");
		DataGridView grid = Assert.IsType<DataGridView>(editor.Controls.Find("dgvConfig", true).Single());
		DataGridViewRow row = grid.Rows.Cast<DataGridViewRow>().Single(item => item.Tag is ConfigLine { Key: "max-players" });
		row.Cells["colValue"].Value = "42";
		Assert.True((bool)WorkflowUiTest.Invoke(editor, "TrySaveCurrentConfiguration")!);
		Assert.Equal(42, _server.MaxPlayers);
		Assert.Equal(1, saves);
		Assert.Equal("42", MinecraftConfigurationSync.ReadProperties(File.ReadAllText(path))["max-players"]);
	});

	[Theory]
	[InlineData("de-DE", true)]
	[InlineData("fr-FR", false)]
	[InlineData("es-ES", true)]
	public void WorkspaceNavigationRendersInSupportedLanguagesAndThemes(string language, bool dark) => WorkflowUiTest.Run(() =>
	{
		string beforeLanguage = LocalizationManager.CurrentLanguageCode;
		bool beforeTheme = ThemeManager.IsDarkMode;
		try
		{
			LocalizationManager.Initialize(language); ThemeManager.Initialize(dark);
			using MinecraftControlCenter form = new(_server);
			form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			Assert.DoesNotContain(Descendants(form), control => control.Text.StartsWith("MinecraftWorkspace.", StringComparison.Ordinal));
			TabControl tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
			tabs.SelectedTab = tabs.TabPages["Settings"];
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			form.Size = form.MinimumSize;
			Application.DoEvents();
			form.Update(); Capture(form, "minecraft-" + language + "-" + dark + ".png"); form.Close();
		}
		finally { LocalizationManager.Initialize(beforeLanguage); ThemeManager.Initialize(beforeTheme); }
	});

	[Theory]
	[InlineData("en-US", true, 1F)]
	[InlineData("fr-FR", false, 1F)]
	[InlineData("de-DE", true, 1.5F)]
	public void WorkspaceInputsUseSynixControlsAndStayInsideTheirCards(string language, bool dark, float scale) => WorkflowUiTest.Run(() =>
	{
		string beforeLanguage = LocalizationManager.CurrentLanguageCode;
		bool beforeTheme = ThemeManager.IsDarkMode;
		try
		{
			LocalizationManager.Initialize(language); ThemeManager.Initialize(dark);
			using MinecraftControlCenter form = new(_server);
			form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			form.Size = form.MinimumSize;
			if (scale != 1F) form.Scale(new SizeF(scale, scale));
			TabControl tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
			foreach ((string page, string inputName) in new[] { ("Players", "minecraftPlayerName"), ("Worlds", "minecraftImportWorldName") })
			{
				tabs.SelectedTab = tabs.TabPages[page];
				WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
				Application.DoEvents();
				TextBox input = Assert.IsType<TextBox>(form.Controls.Find(inputName, true).Single());
				input.Text = page == "Players" ? "SamplePlayer" : "Adventure World";
				ModernSettingsCard card = Assert.IsType<ModernSettingsCard>(input.Parent);
				Assert.Equal(BorderStyle.None, input.BorderStyle);
				Assert.Equal(SettingsPalette.Input, card.FillColor);
				Assert.Equal(SettingsPalette.Input, input.BackColor);
				Assert.Equal(SettingsPalette.PrimaryText, input.ForeColor);
				Assert.True(card.DisplayRectangle.Contains(input.Bounds));
				Assert.True(card.Parent!.ClientRectangle.Contains(card.Bounds));
				Assert.Equal(tabs.ClientRectangle, tabs.SelectedTab!.Bounds);
				Assert.True(tabs.RectangleToScreen(tabs.ClientRectangle).Contains(card.RectangleToScreen(card.ClientRectangle)));
				Assert.True(tabs.Parent!.ClientRectangle.Contains(tabs.Bounds));
				foreach (Control ancestor in new[] { card.Parent!, card.Parent!.Parent!, tabs.SelectedTab! })
					Assert.True(ancestor.Parent!.ClientRectangle.Contains(ancestor.Bounds), $"The {page} layout extends outside {ancestor.Parent.GetType().Name}.");
				form.Update(); Capture(form, "minecraft-styled-" + page + "-" + language + ".png");
			}
			ModernSettingsComboBox actions = Assert.IsType<ModernSettingsComboBox>(form.Controls.Find("minecraftPlayerAction", true).Single());
			Assert.Equal(DrawMode.OwnerDrawFixed, actions.DrawMode);
			Assert.Equal(SettingsPalette.Input, actions.BackColor);
			Assert.Equal(SettingsPalette.Border, actions.BorderColor);
			form.Close();
		}
		finally { LocalizationManager.Initialize(beforeLanguage); ThemeManager.Initialize(beforeTheme); }
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void DiagnosticDetailsWrapAndResizeInsteadOfBeingEllipsized(bool dark) => WorkflowUiTest.Run(() =>
	{
		bool beforeTheme = ThemeManager.IsDarkMode;
		try
		{
			ThemeManager.Initialize(dark);
			using MinecraftControlCenter form = new(_server);
			form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			TabControl tabs = Assert.IsAssignableFrom<TabControl>(form.Controls.Find("minecraftWorkspaceTabs", true).Single());
			tabs.SelectedTab = tabs.TabPages["Diagnostics"];
			WorkflowUiTest.WaitUntil(() => !form.UseWaitCursor);
			form.Size = form.MinimumSize;
			DataGridView grid = Assert.IsType<DataGridView>(form.Controls.Find("minecraftDiagnosticsGrid", true).Single());
			string detail = string.Join(" ", Enumerable.Repeat(MinecraftControlCenter.TextFor("NoLogFindings"), 3));
			grid.Rows.Clear(); grid.Rows.Add("Recent logs", detail);
			Assert.True(grid.DefaultCellStyle.WrapMode == DataGridViewTriState.True, "Window initialization must preserve wrapped diagnostic rows.");
			// Reapplying the theme must not restore the original one-line style.
			ThemeManager.Apply(form); Application.DoEvents(); form.Update();
			Assert.True(grid.Rows[0].Cells["Detail"].InheritedStyle.WrapMode == DataGridViewTriState.True,
				$"Wrapping: grid={grid.DefaultCellStyle.WrapMode}; rows={grid.RowsDefaultCellStyle.WrapMode}; " +
				$"row={grid.Rows[0].DefaultCellStyle.WrapMode}; template={grid.RowTemplate.DefaultCellStyle.WrapMode}; " +
				$"column={grid.Columns["Detail"]!.DefaultCellStyle.WrapMode}; cell={grid.Rows[0].Cells["Detail"].Style.WrapMode}");
			Assert.Equal(DataGridViewAutoSizeRowsMode.AllCells, grid.AutoSizeRowsMode);
			Assert.True(grid.Columns["Detail"]!.Width > grid.Columns["Area"]!.Width * 2);
			Assert.True(grid.Rows[0].Height > 70);
			Assert.Equal(detail, grid.Rows[0].Cells["Detail"].Value);
			Capture(form, "minecraft-wrapped-diagnostics-" + dark + ".png"); form.Close();
		}
		finally { ThemeManager.Initialize(beforeTheme); }
	});

	[Theory]
	[InlineData(true, 0)]
	[InlineData(false, 0)]
	[InlineData(true, 1)]
	[InlineData(false, 1)]
	[InlineData(true, 2)]
	[InlineData(false, 2)]
	public void CompatibilityReportUsesThemedReadOnlyResultsNotAFileChangePreview(bool dark, int scenario) => WorkflowUiTest.Run(() =>
	{
		bool beforeTheme = ThemeManager.IsDarkMode;
		try
		{
			ThemeManager.Initialize(dark);
			MinecraftCompatibilityReport report = new(scenario == 0 ? [] : [new("mods/example.jar", "example", "1.0", "Fabric", false, [])],
				scenario == 2 ? [new("mods/example.jar", MinecraftControlCenter.TextFor("NoCompatibilityFindings"))] : []);
			using MinecraftChangePreview form = new(MinecraftControlCenter.TextFor("Checks"), report);
			form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.Show();
			form.Size = form.MinimumSize; Application.DoEvents(); form.Update();
			Assert.Equal(SettingsPalette.Window, form.BackColor);
			Assert.DoesNotContain(Descendants(form), control => control.BackColor == SystemColors.Control);
			Assert.Empty(form.Controls.Find("minecraftApplyChanges", true));
			Assert.Equal(DialogResult.None, form.DialogResult);
			DataGridView grid = Assert.IsType<DataGridView>(form.Controls.Find("minecraftChangePreviewGrid", true).Single());
			Assert.Equal(new[] { "Area", "Detail" }, grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Name));
			Assert.True(grid.ReadOnly);
			Assert.Single(grid.Rows.Cast<DataGridViewRow>());
			Assert.Equal(MinecraftControlCenter.TextFor("CompatibilitySummary", scenario == 0 ? 0 : 1, scenario == 2 ? 1 : 0),
				form.Controls.Find("minecraftPreviewSummary", true).Single().Text);
			if (scenario < 2)
				Assert.Equal(MinecraftControlCenter.TextFor(scenario == 0 ? "NoCompatibilityAddOns" : "NoCompatibilityFindings"), grid.Rows[0].Cells["Detail"].Value);
			TextBox notes = Assert.IsType<TextBox>(form.Controls.Find("minecraftPreviewNotes", true).Single());
			Assert.IsType<ModernSettingsCard>(notes.Parent);
			Assert.Equal(BorderStyle.None, notes.BorderStyle);
			Assert.True(notes.ReadOnly);
			Assert.True(notes.WordWrap);
			Capture(form, "minecraft-compatibility-report-" + dark + "-" + scenario + ".png"); form.Close();
		}
		finally { ThemeManager.Initialize(beforeTheme); }
	});

	[Fact]
	public void StandalonePlayerMenuIsHiddenOnlyForMinecraftAndUnavailableServers() => WorkflowUiTest.Run(() =>
	{
		using ToolStripMenuItem item = new();
		foreach (GameInfo game in GameDatabase.GetGames)
		{
			foreach (string status in new[] { "Stopped", "Running" })
			{
				GameServer server = new() { Game = game.Game, Status = status };
				bool expected = !GameDatabase.IsMinecraft(game.Game) && status == "Running" && GameDatabase.SupportsPlayerManagement(server);
				MainGUI.UpdatePlayerManagementMenuItem(item, server);
				Assert.Equal(expected, item.Available);
				Assert.Equal(expected, item.Enabled);
			}
		}
		foreach (GameServer? server in new GameServer?[]
		{
			new() { Game = "Minecraft", MinecraftEdition = "Java", Status = "Running" },
			new() { Game = "Minecraft", MinecraftEdition = "Bedrock", Status = "Running" },
			new() { Game = "Minecraft Bedrock", Status = "Running" }, null
		})
		{
			MainGUI.UpdatePlayerManagementMenuItem(item, server);
			Assert.False(item.Available);
			Assert.False(item.Enabled);
		}
	});

	private static IEnumerable<Control> Descendants(Control control)
	{
		foreach (Control child in control.Controls)
		{
			yield return child;
			foreach (Control nested in Descendants(child)) yield return nested;
		}
	}

	private static void Capture(Form form, string name)
	{
		string? root = Environment.GetEnvironmentVariable("SYNIX_TEST_UI_PREVIEW_DIR");
		if (string.IsNullOrWhiteSpace(root)) return;
		Directory.CreateDirectory(root);
		using Bitmap bitmap = new(form.Width, form.Height);
		form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
		bitmap.Save(Path.Combine(root, name), ImageFormat.Png);
	}

	public void Dispose()
	{
		ModPackageManager.DataRootOverride = _previousData;
		Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), Path.GetDirectoryName(Path.GetFullPath(_root)));
		Assert.StartsWith("SynixMinecraftUi-", Path.GetFileName(_root));
		ModPathSafety.EnsureTreeHasNoLinks(_root);
		Directory.Delete(_root, true);
	}
}
