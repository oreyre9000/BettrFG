#pragma warning disable CS8981
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BettrFG.DeluxUI;

namespace BetterFG.Installer;

public sealed partial class installerform : DeluxForm
{
    private enum bfgop
    {
        Install,
        Modify,
        Uninstall
    }

    private sealed class textholder
    {
        private string text = "";
        public event EventHandler? TextChanged;

        public string Text
        {
            get => text;
            set
            {
                text = value;
                TextChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private static readonly HttpClient http = new HttpClient();

    private readonly textholder gamePathBox = new();
    private readonly DeluxLog logBox;
    private readonly DeluxButton installButton;
    private readonly DeluxButton modifyButton;
    private readonly DeluxButton uninstallButton;
    private readonly DeluxButton opInstallButton;
    private readonly DeluxLabel statusLabel;
    private readonly DeluxLabel hubStatusLabel;
    private readonly DeluxLabel hubFolderLabel;
    private readonly DeluxProgress progressBar;

    private readonly DeluxLabel stepTitleLabel;
    private readonly DeluxButton steamButton;
    private readonly DeluxButton epicButton;
    private readonly DeluxButton browseButton;
    private readonly DeluxButton openFolderButton;
    private readonly DeluxButton launchButton;
    private readonly DeluxButton backButton;
    private readonly DeluxCombo versionCombo;
    private readonly newscard news = new() { Location = new Point(212, 318), Size = new Size(328, 116) };
    private string? steamPath;
    private string? epicPath;
    private string? lastBrowsedFolder;
    private readonly List<DeluxWidget> step1Controls = new();
    private readonly List<DeluxWidget> step2Controls = new();
    private readonly List<DeluxWidget> step3Controls = new();
    private readonly List<DeluxWidget> logControls = new();
    private int currentStep = 1;
    private bfgop currentOp;

    private releaseinfo? latestRelease;
    private releaseinfo? selectedRelease;
    private List<releaseinfo> availableReleases = new();
    private bool releaseCheckRunning;

    private static readonly Bitmap steamIconTex = LoadBitmap("assets.icon_logo_steam.png");
    private static readonly Bitmap epicIconTex = LoadBitmap("assets.icon_logo_epic.png");
    private static readonly Bitmap logoTex = LoadBitmap("assets.ui.betterfglogo.png");
    private static readonly Icon appIcon = LoadIcon("assets.betterfg.ico");

    public installerform()
    {
        if (!http.DefaultRequestHeaders.UserAgent.Any())
            http.DefaultRequestHeaders.UserAgent.ParseAdd("BettrFG.Installer");
        http.Timeout = Timeout.InfiniteTimeSpan;

        var stampedPath = RecordInstallerPath();

        Text = installerstuff.InstallerName;
        PanelSize = new Size(752, 526);
        Icon = appIcon;
        BuildCaption(installerstuff.InstallerName, appIcon);

        var logoH = 50;
        var logoW = (int)(logoTex.Width * (logoH / (float)logoTex.Height));
        var logo = new DeluxCaption { Glyph = DeluxGlyph.Icon, Picture = logoTex, Location = new Point(9, 6), Size = new Size(logoW, logoH) };
        AddContent(logo);

        stepTitleLabel = new DeluxLabel
        {
            Text = "Step 1 of 3 / Choose your Fall Guys",
            Font = DeluxArt.Font(16, true),
            Upper = true,
            Location = new Point(9, 62)
        };
        AddContent(stepTitleLabel);

        backButton = new DeluxButton
        {
            Text = "Back",
            IconGlyph = "\uE72B",
            Location = new Point(634, 28),
            Size = new Size(110, 30)
        };
        backButton.Click += (_, _) => { if (currentStep > 1) BeginFade(currentStep - 1); };
        AddContent(backButton);

        var installs = GetFallGuysInstalls();
        steamPath = installs.FirstOrDefault(x => x.Store == "Steam").Path;
        epicPath = installs.FirstOrDefault(x => x.Store == "Epic").Path;
        lastBrowsedFolder = ReadLastBrowsedFolder();

        gamePathBox.TextChanged += (_, _) => RefreshInstallState();

        steamButton = new DeluxButton
        {
            Text = "Steam",
            TextAlign = ContentAlignment.MiddleLeft,
            LeftIcon = steamIconTex,
            Location = new Point(226, 120),
            Size = new Size(300, 50)
        };
        steamButton.Click += (_, _) => ChooseAndAdvance(steamPath);
        AddContent(steamButton);
        step1Controls.Add(steamButton);

        epicButton = new DeluxButton
        {
            Text = "Epic",
            TextAlign = ContentAlignment.MiddleLeft,
            LeftIcon = epicIconTex,
            Location = new Point(226, 184),
            Size = new Size(300, 50)
        };
        epicButton.Click += (_, _) => ChooseAndAdvance(epicPath);
        AddContent(epicButton);
        step1Controls.Add(epicButton);

        browseButton = new DeluxButton
        {
            Text = "Browse",
            IconGlyph = "\uE838",
            Location = new Point(226, 248),
            Size = new Size(300, 50)
        };
        browseButton.Click += (_, _) => BrowseGameFolder();
        AddContent(browseButton);
        step1Controls.Add(browseButton);
        AddContent(news);

        hubFolderLabel = new DeluxLabel
        {
            Text = "",
            Font = DeluxArt.Font(13),
            Dim = true,
            Location = new Point(10, 100)
        };

        hubStatusLabel = new DeluxLabel
        {
            Text = "checking install...",
            Font = DeluxArt.Font(16, true),
            Location = new Point(10, 122)
        };

        installButton = new DeluxButton
        {
            Text = "Install",
            IconGlyph = "\uE896",
            Style = DeluxStyle.Blue,
            Location = new Point(226, 196),
            Size = new Size(300, 46)
        };
        installButton.Click += (_, _) => { currentOp = bfgop.Install; BeginFade(3); };

        modifyButton = new DeluxButton
        {
            Text = "Install a specific version",
            IconGlyph = "\uE81C",
            Location = new Point(226, 250),
            Size = new Size(300, 40)
        };
        modifyButton.Click += (_, _) => { currentOp = bfgop.Modify; BeginFade(3); };

        uninstallButton = new DeluxButton
        {
            Text = "Uninstall",
            IconGlyph = "\uE74D",
            Location = new Point(226, 298),
            Size = new Size(300, 40)
        };
        uninstallButton.Click += (_, _) => StartUninstall();

        step2Controls.Add(hubFolderLabel);
        step2Controls.Add(hubStatusLabel);
        step2Controls.Add(installButton);
        step2Controls.Add(modifyButton);
        step2Controls.Add(uninstallButton);

        versionCombo = new DeluxCombo
        {
            Location = new Point(10, 122),
            Size = new Size(180, 28)
        };
        versionCombo.SelectedIndexChanged += (_, _) =>
        {
            if (versionCombo.SelectedIndex >= 0 && versionCombo.SelectedIndex < availableReleases.Count)
                selectedRelease = availableReleases[versionCombo.SelectedIndex];
        };

        opInstallButton = new DeluxButton
        {
            Text = "Install this version",
            IconGlyph = "\uE896",
            Style = DeluxStyle.Blue,
            Location = new Point(200, 122),
            Size = new Size(170, 28)
        };
        opInstallButton.Click += async (_, _) => await InstallBetterfgAsync();

        openFolderButton = new DeluxButton
        {
            Text = "Open plugins folder",
            IconGlyph = "\uE8B7",
            Location = new Point(10, 160),
            Size = new Size(165, 28)
        };
        openFolderButton.Click += (_, _) => OpenPluginsFolder();

        launchButton = new DeluxButton
        {
            Text = "Launch Fall Guys",
            IconGlyph = "\uE768",
            Style = DeluxStyle.Blue,
            Location = new Point(181, 160),
            Size = new Size(160, 28)
        };
        launchButton.Click += (_, _) => LaunchGame();

        step3Controls.Add(versionCombo);
        step3Controls.Add(opInstallButton);
        step3Controls.Add(openFolderButton);
        step3Controls.Add(launchButton);

        statusLabel = new DeluxLabel
        {
            Text = "status: waiting",
            Font = DeluxArt.Font(13),
            Dim = true,
            Location = new Point(10, 196)
        };

        logBox = new DeluxLog
        {
            Location = new Point(9, 214),
            Size = new Size(735, 240)
        };

        progressBar = new DeluxProgress
        {
            Location = new Point(9, 460),
            Size = new Size(735, 20),
            Minimum = 0,
            Maximum = 100,
            Value = 0
        };

        logControls.Add(statusLabel);
        logControls.Add(logBox);
        logControls.Add(progressBar);

        foreach (var w in new DeluxWidget[] { hubFolderLabel, hubStatusLabel, installButton, modifyButton, uninstallButton, versionCombo, opInstallButton, openFolderButton, launchButton, statusLabel, logBox, progressBar })
            AddContent(w);

        Log($"{installerstuff.DisplayName} installer booted");
        if (stampedPath != null)
            Log("stamped installer path into " + installerstuff.InstallerPathStampFile + " so the in-game updater can find me");
        else
            Log("couldnt stamp installer path (running from a weird spot?), in-game updater will fall back to the release page");
        Log("release page: " + installerstuff.ReleasePageUrl);
        Log($"found {installs.Count} Fall Guys install(s): steam={(steamPath != null)}, epic={(epicPath != null)}");

        var viewer = AddContent(new newsviewer(news) { Location = Point.Empty, Size = new Size(PanelSize.Width, PanelSize.Height - TitleH), Fade = FadeSwap, SetFocus = SetFocus });
        news.Viewer = viewer;

        ShowStep(1);
        Shown += (_, _) => FadeIn();
        Shown += async (_, _) => await RefreshReleaseStateAsync();
        Shown += async (_, _) => await news.LoadAsync(http);
    }

    private void BeginFade(int nextStep) => FadeSwap(() => ShowStep(nextStep));

    private void ShowStep(int step)
    {
        currentStep = step;
        foreach (var c in step1Controls) c.Visible = step == 1;
        news.SetShown(step == 1);
        foreach (var c in step2Controls) c.Visible = step == 2;
        foreach (var c in step3Controls) c.Visible = step == 3;
        foreach (var c in logControls) c.Visible = step == 3;

        stepTitleLabel.Visible = step > 1;
        if (step == 2)
            stepTitleLabel.Text = "Manage " + installerstuff.DisplayName;

        if (step == 1)
            RefreshLauncherButtons();

        RefreshInstallState();

        if (step == 3)
            EnterOperation();
    }

    private void EnterOperation()
    {
        var modify = currentOp == bfgop.Modify;
        versionCombo.Visible = modify;
        opInstallButton.Visible = modify;

        if (currentOp == bfgop.Install)
        {
            stepTitleLabel.Text = "Installing";
            _ = InstallBetterfgAsync();
        }
        else if (currentOp == bfgop.Uninstall)
        {
            stepTitleLabel.Text = "Uninstalling";
            UninstallBetterfg();
        }
        else
        {
            stepTitleLabel.Text = "Install a specific version";
        }
    }

    private void ChooseAndAdvance(string? path)
    {
        if (path == null)
            return;
        gamePathBox.Text = path;
        BeginFade(2);
    }

    private void BrowseGameFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Pick your Fall Guys folder"
        };

        var start = lastBrowsedFolder ?? steamPath ?? epicPath;
        if (!string.IsNullOrWhiteSpace(start) && Directory.Exists(start))
            dialog.SelectedPath = start;

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var chosen = dialog.SelectedPath;
        if (!File.Exists(Path.Combine(chosen, "FallGuys_client_game.exe")))
        {
            MessageBox.Show(this, "That folder doesn't have FallGuys_client_game.exe in it. Pick the actual Fall Guys folder.", "Wrong folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        lastBrowsedFolder = chosen;
        WriteLastBrowsedFolder(chosen);
        gamePathBox.Text = chosen;
        BeginFade(2);
    }

    private void RefreshLauncherButtons()
    {
        ConfigLauncher(steamButton, "Steam", steamPath, false);
        ConfigLauncher(epicButton, "Epic", epicPath, false);
        ConfigLauncher(browseButton, "Browse", lastBrowsedFolder, true);
    }

    private void ConfigLauncher(DeluxButton btn, string label, string? path, bool isBrowse)
    {
        var valid = path != null && File.Exists(Path.Combine(path, "FallGuys_client_game.exe"));
        btn.Tip = valid ? path! : "";

        if (!valid)
        {
            btn.Text = isBrowse ? "Browse for your Fall Guys folder" : label + "  -  Fall Guys not found here";
            btn.Enabled = isBrowse;
            btn.Style = DeluxStyle.Default;
            return;
        }

        btn.Enabled = true;
        var installed = GetInstalledVersion(path!);
        if (installed != null)
        {
            btn.Text = $"{label}  -  {installerstuff.DisplayName} {VersionText(installed)} installed";
            btn.Style = DeluxStyle.Yellow;
        }
        else
        {
            btn.Text = $"{label}  -  mods not installed";
            btn.Style = DeluxStyle.Default;
        }
    }

    private void RefreshInstallState()
    {
        var gameFolder = TryGetGameFolderQuiet(gamePathBox.Text);
        backButton.Visible = currentStep > 1;
        backButton.Enabled = currentStep > 1;

        hubFolderLabel.Text = gameFolder == null ? "no Fall Guys folder picked" : "folder: " + gameFolder;

        var installedVersion = gameFolder == null ? null : GetInstalledVersion(gameFolder);
        var latestText = latestRelease?.version;

        if (installedVersion == null)
        {
            hubStatusLabel.Text = latestRelease == null
                ? $"{installerstuff.DisplayName} is not installed here"
                : $"{installerstuff.DisplayName} is not installed  -  latest is {latestText}";
            installButton.Text = latestRelease == null ? "Install" : $"Install {latestText}";
        }
        else
        {
            var iv = VersionText(installedVersion);
            if (latestRelease != null && Version.TryParse(latestRelease.version, out var lv) && NormalizeVersion(installedVersion) < NormalizeVersion(lv))
            {
                hubStatusLabel.Text = $"{installerstuff.DisplayName} {iv} installed  -  update to {latestText} available";
                installButton.Text = $"Update to {latestText}";
            }
            else if (latestRelease != null)
            {
                hubStatusLabel.Text = $"{installerstuff.DisplayName} {iv} installed  -  up to date";
                installButton.Text = $"Reinstall {latestText}";
            }
            else
            {
                hubStatusLabel.Text = $"{installerstuff.DisplayName} {iv} installed";
                installButton.Text = "Reinstall";
            }
        }

        installButton.Enabled = gameFolder != null && latestRelease != null;
        modifyButton.Enabled = gameFolder != null && availableReleases.Count > 0;
        uninstallButton.Visible = currentStep == 2 && installedVersion != null;

        var isSteam = gameFolder != null && gameFolder.IndexOf("steamapps", StringComparison.OrdinalIgnoreCase) >= 0;
        launchButton.Visible = currentStep == 3 && installedVersion != null && isSteam;
    }

    private void Log(string text)
    {
        logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
    }

    private void SetBusy(bool busy, string statusText)
    {
        installButton.Enabled = !busy;
        modifyButton.Enabled = !busy;
        uninstallButton.Enabled = !busy;
        opInstallButton.Enabled = !busy;
        backButton.Enabled = !busy && currentStep > 1;
        statusLabel.Text = statusText;
        UseWaitCursor = busy;
    }

    private void SetProgress(int percent, string statusText)
    {
        if (percent < progressBar.Minimum) percent = progressBar.Minimum;
        if (percent > progressBar.Maximum) percent = progressBar.Maximum;
        progressBar.Value = percent;
        statusLabel.Text = statusText;
        progressBar.Refresh();
        statusLabel.Refresh();
    }

    private static Bitmap LoadBitmap(string endsWithName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var resourceName = asm.GetManifestResourceNames()
            .FirstOrDefault(x => x.EndsWith(endsWithName, StringComparison.OrdinalIgnoreCase));

        if (resourceName == null)
            throw new InvalidOperationException("missing installer texture " + endsWithName);

        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("failed opening installer texture " + endsWithName);
        return new Bitmap(stream);
    }

    private static Icon LoadIcon(string endsWithName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var resourceName = asm.GetManifestResourceNames()
            .FirstOrDefault(x => x.EndsWith(endsWithName, StringComparison.OrdinalIgnoreCase));

        if (resourceName == null)
            throw new InvalidOperationException("missing installer icon " + endsWithName);

        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("failed opening installer icon " + endsWithName);
        return new Icon(stream);
    }

}
#pragma warning restore CS8981
