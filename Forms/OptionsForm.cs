// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    OptionsForm.cs
// Author:  LiteDeploy contributors
// Date:    2025-05-30
// Purpose: Options window (settings of the Windows user, UserSettings). The
//          usual settings only, unless "Show all settings" is checked: the
//          rows of the others are hidden and the window shrinks.
//          One folder: the shared folder of the team, whose layout is fixed
//          (SharedLayout). A folder set apart is edited in settings.xml only;
//          the window says so when there is one. The path is typed (a hint
//          shows the expected form), the folder dialog starts at the typed
//          value, and Save warns (Save anyway) when a folder in use cannot be
//          read from this computer, or when SIW or a portable tool is not
//          signed by its publisher. The settings scroll above a bar that
//          keeps Save and Cancel visible; a window taller than the screen is
//          shortened to fit it.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace LiteDeploy
{
    public partial class OptionsForm : Form
    {
        // Order of the items of languageCombo
        static readonly String[] Languages = { Localization.Automatic, Localization.English, Localization.French };

        public OptionsForm()
        {
            InitializeComponent();
            MakeScrollable();
            Localization.Apply(this);
            Theme.Apply(this);
            Load += (s, e) =>
            {
                MeasureRows();
                LayoutRows();
                CenterToParent();
                KeepOnScreen();
                showAllCheckBox.CheckedChanged += (s2, e2) => { LayoutRows(); KeepOnScreen(); };
            };
        }

        // ---- Usual settings, or all of them -----------------------------------------------------

        /// <summary>One line of settings: its controls and their place in the designer, hidden with the usual settings only unless Usual.</summary>
        sealed class SettingRow
        {
            public Control[] Controls;
            public bool Usual;
            public int[] Tops;
            /// <summary>Top of the row in the designer, and the height it takes (down to the next row, or to the bottom of its group).</summary>
            public int Top, Height;
        }

        Panel content, bar;
        int normalWidth;
        const int GroupGap = 6;
        readonly List<KeyValuePair<GroupBox, List<SettingRow>>> groups = new List<KeyValuePair<GroupBox, List<SettingRow>>>();

        static SettingRow Usual(params Control[] controls) { return new SettingRow { Controls = controls, Usual = true }; }
        static SettingRow Other(params Control[] controls) { return new SettingRow { Controls = controls }; }

        // Once the window is scaled (Load): the rows of each group, from top to bottom
        void MeasureRows()
        {
            normalWidth = Width;
            AddGroup(groupBox2,
                Usual(languageLabel, languageCombo, themeLabel, themeCombo),
                Other(AutoUpADOnStartCheckBox),
                Other(deploymentsCheckBox),
                Usual(checkUpdatesCheckBox),
                Usual(webCheckBox),
                Other(elevatedCheckBox));
            SettingRow unsigned = Other(unsignedModulesCheckBox);
            unsigned.Usual = unsignedModulesCheckBox.Checked;   // never on without being seen
            AddGroup(updatesGroup,
                Usual(sharedRootLabel, sharedRootBox, sharedRootButton, sharedRootInfo),
                Usual(hoursLabel, hoursStartBox, hoursEndBox),
                unsigned,
                Usual(accountLabel, accountCombo),
                Other(methodLabel, methodCombo),
                Other(includeServersCheckBox),
                Other(parallelLabel, parallelBox),
                Other(warnLabel, warnBox),
                Other(postponeCheckBox),
                Other(messageLanguageLabel, messageLanguageCombo));
        }

        void AddGroup(GroupBox group, params SettingRow[] rows)
        {
            foreach (SettingRow r in rows)
            {
                r.Tops = r.Controls.Select(c => c.Top).ToArray();
                r.Top = r.Tops.Min();
            }
            for (int i = 0; i < rows.Length; i++)
                rows[i].Height = (i + 1 < rows.Length ? rows[i + 1].Top : group.Height) - rows[i].Top;
            groups.Add(new KeyValuePair<GroupBox, List<SettingRow>>(group, rows.ToList()));
        }

        // Shows the rows asked for, one under the other, and fits the window to them
        void LayoutRows()
        {
            bool all = showAllCheckBox.Checked;
            content.SuspendLayout();
            content.AutoScrollPosition = System.Drawing.Point.Empty;
            int groupTop = groupBox2.Left;   // same margin above as on the left
            int bottom = groupTop;
            foreach (KeyValuePair<GroupBox, List<SettingRow>> g in groups)
            {
                int top = g.Value[0].Top;
                foreach (SettingRow r in g.Value)
                {
                    bool shown = all || r.Usual;
                    for (int i = 0; i < r.Controls.Length; i++)
                    {
                        r.Controls[i].Visible = shown;
                        if (shown) r.Controls[i].Top = top + r.Tops[i] - r.Top;
                    }
                    if (shown) top += r.Height;
                }
                g.Key.Visible = all || g.Value.Any(r => r.Usual);
                if (!g.Key.Visible) continue;
                g.Key.Top = groupTop;
                g.Key.Height = top;
                bottom = g.Key.Bottom;
                groupTop = bottom + GroupGap;
            }
            content.ResumeLayout(true);
            Width = normalWidth;
            ClientSize = new System.Drawing.Size(ClientSize.Width, bottom + content.AutoScrollMargin.Height + bar.Height);
            FitScreen();
            UpdateSharedInfo();
        }

        // The settings scroll above a bar that keeps Save and Cancel in view (low screen resolutions)
        void MakeScrollable()
        {
            int barTop = updatesGroup.Bottom + 4;
            bar = new Panel { Dock = DockStyle.Bottom, Height = ClientSize.Height - barTop };
            content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMargin = new System.Drawing.Size(0, 8) };
            SuspendLayout();
            foreach (Control c in new Control[] { groupBox2, updatesGroup })
            {
                Controls.Remove(c);
                content.Controls.Add(c);
            }
            foreach (Control b in new Control[] { showAllCheckBox, ApplyButton, cancelButton })
            {
                Controls.Remove(b);
                b.Top -= barTop;
                bar.Controls.Add(b);
            }
            Controls.Add(bar);
            Controls.Add(content);
            content.BringToFront();
            ResumeLayout(true);
        }

        /// <summary>The height of the window on a screen whose working area is <paramref name="available"/> pixels high (a small margin kept). Unit-tested.</summary>
        internal static int FittingHeight(int wanted, int available)
        {
            const int Margin = 16;
            return Math.Max(200, Math.Min(wanted, available - Margin));
        }

        // Taller than the screen: the window fits it (the settings scroll), wider by the scroll bar
        void FitScreen()
        {
            System.Drawing.Rectangle area = Screen.FromControl(Owner ?? (Control)this).WorkingArea;
            int height = FittingHeight(Height, area.Height);
            if (height >= Height) return;
            Height = height;
            Width += SystemInformation.VerticalScrollBarWidth;
        }

        void KeepOnScreen()
        {
            System.Drawing.Rectangle area = Screen.FromControl(Owner ?? (Control)this).WorkingArea;
            if (Top < area.Top) Top = area.Top;
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }

        private void OptionsForm_Load(object sender, EventArgs e)
        {
            UserSettings current = UserSettings.Current;
            languageCombo.SelectedIndex = Math.Max(0, Array.IndexOf(Languages, current.Language));
            AutoUpADOnStartCheckBox.Checked = current.AutoUpdateAdOnStartup;
            checkUpdatesCheckBox.Checked = current.CheckUpdatesOnStartup;
            deploymentsCheckBox.Checked = current.ShowStandaloneDeployments;
            elevatedCheckBox.Checked = current.StartElevated;
            themeCombo.SelectedIndex = Math.Max(0, Array.IndexOf(Themes, current.Theme));
            webCheckBox.Checked = current.WebCheckOnStartup;
            showAllCheckBox.Checked = current.OptionsShowAll;
            sharedRootBox.Text = current.SharedRoot ?? "";
            hoursStartBox.Text = current.BusinessHoursStart;
            hoursEndBox.Text = current.BusinessHoursEnd;
            unsignedModulesCheckBox.Checked = current.AllowUnsignedModules;
            includeServersCheckBox.Checked = current.IncludeServers;
            parallelBox.Value = UserSettings.ClampParallelism(current.UpdatesParallelism);
            warnBox.Value = CloseWarning.ClampSeconds(current.CloseWarningSeconds);
            postponeCheckBox.Checked = current.CloseWarningPostpone;
            messageLanguageCombo.Items.AddRange(new Object[] {
                Localization.T("OptionsForm.MessageLanguageApp", "Same as LiteDeploy"),
                "Français",
                "English",
                Localization.T("OptionsForm.MessageLanguageComputer", "Language of the Windows of each computer") });
            messageLanguageCombo.SelectedIndex = Math.Max(0, Array.IndexOf(MessageLanguages, current.UserMessageLanguage));
            SetCue(sharedRootBox, FolderCheck.ShareHint);

            // Account of the software updates: the current user or a stored credential
            accountCombo.Items.Add(Localization.T("OptionsForm.CurrentUser", "Current user"));
            try
            {
                foreach (LiteSuite.StoredCredential c in LiteSuite.CredentialStore.List())
                    accountCombo.Items.Add(c.Name);
            }
            catch (Exception) { }
            int index = accountCombo.Items.IndexOf(current.UpdateCredential ?? "");
            accountCombo.SelectedIndex = index > 0 ? index : 0;

            // Same order as RemoteRunner.Methods
            methodCombo.Items.Add(Localization.T("OptionsForm.MethodWinRm", "WinRM + SYSTEM task (recommended)"));
            methodCombo.Items.Add(Localization.T("OptionsForm.MethodPsExec", "PsExec"));
            methodCombo.SelectedIndex = Math.Max(0, Array.IndexOf(RemoteRunner.Methods, current.RemoteMethod));
        }

        // Order of the items of themeCombo
        static readonly String[] Themes = { Theme.Automatic, Theme.Light, Theme.Dark };
        /// <summary>Values of UserSettings.UserMessageLanguage, in the order of the list.</summary>
        static readonly String[] MessageLanguages = { UserSettings.MessageLanguageApp, CloseWarning.LanguageFrench, CloseWarning.LanguageEnglish, CloseWarning.LanguageComputer };

        // The layout of the shared folder; and how many folders settings.xml sets apart from it (no box for them)
        void UpdateSharedInfo()
        {
            int apart = SharedLayout.CountApart(UserSettings.Current);
            sharedRootInfo.Text = apart > 0
                ? Localization.F("OptionsForm.SharedApart", "Installers, LiteDeploy\\modules, LiteDeploy\\catalogs, LiteDeploy\\hotfixes, SIW and Tools. {0} folder(s) set elsewhere in settings.xml.", apart)
                : Localization.T("OptionsForm.SharedInfo", "Holds the installers and, when used, LiteDeploy\\modules, LiteDeploy\\catalogs, LiteDeploy\\hotfixes, SIW and Tools.");
        }

        private void sharedRootButton_Click(object sender, EventArgs e)
        {
            BrowseShared(sharedRootBox);
        }

        // The box is the main input (a network share is usually typed or pasted); the dialog starts at its
        // value when one is typed, and the shares are under Network
        private void BrowseShared(TextBox box)
        {
            String description = DirectoryBrowser.Description;
            String selected = DirectoryBrowser.SelectedPath;
            try
            {
                DirectoryBrowser.Description = Localization.T("OptionsForm.BrowseShare", "Choose the shared folder (shares are under Network), or type its path in the box.");
                DirectoryBrowser.SelectedPath = FolderCheck.StartFolder(box.Text) ?? "";
                if (DirectoryBrowser.ShowDialog(this) == DialogResult.OK)
                    box.Text = DirectoryBrowser.SelectedPath;
            }
            finally
            {
                DirectoryBrowser.Description = description;
                DirectoryBrowser.SelectedPath = selected;
            }
        }

        /// <summary>Opens on the software updates settings (shared folder box focused).</summary>
        public void FocusSoftwareUpdates()
        {
            Shown += (s, e) => { sharedRootBox.Focus(); sharedRootBox.SelectAll(); };
        }

        // EM_SETCUEBANNER: grey hint shown while a box is empty (wParam 1: also while it has the focus)
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, String lParam);
        const int EM_SETCUEBANNER = 0x1501;

        static void SetCue(TextBox box, String cue)
        {
            try { SendMessage(box.Handle, EM_SETCUEBANNER, (IntPtr)1, cue); }
            catch (Exception) { }   // no hint
        }

        /// <summary>
        /// The shared folders that cannot be used from this computer (not found, not readable, no answer), one
        /// line each; empty when they are fine or not set. Each check waits a few seconds at most.
        /// </summary>
        private List<String> FolderProblems(params String[] folders)
        {
            List<String> problems = new List<String>();
            Cursor = Cursors.WaitCursor;
            try
            {
                foreach (String folder in folders)
                {
                    String why = FolderCheck.Describe(FolderCheck.Probe(folder, TimeSpan.FromSeconds(8)));
                    if (why != null) problems.Add(Localization.F("OptionsForm.FolderProblem", "{0}: {1}", folder, why));
                }
            }
            finally { Cursor = Cursors.Default; }
            return problems;
        }

        private void ApplyButton_Click(object sender, EventArgs e)
        {
            // The settings that are not in this window are kept
            UserSettings settings = UserSettings.Current.Clone();
            String root = sharedRootBox.Text.Trim();
            TimeSpan start, end;
            if (root.Length > 0 && !IsShare(root))
            {
                MessageBox.Show(this, Localization.T("OptionsForm.BadRoot", "The shared folder must be a network path: \\\\server\\share."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!TimeSpan.TryParse(hoursStartBox.Text.Trim(), out start) || !TimeSpan.TryParse(hoursEndBox.Text.Trim(), out end) || end <= start)
            {
                MessageBox.Show(this, Localization.T("OptionsForm.BadHours", "Business hours: start and end as HH:mm, the end after the start."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            settings.SharedRoot = root;
            SharedLayout.Simplify(settings);   // a folder at its place in the shared folder is not set apart
            // Exists and readable from this computer: a warning only (a share can be down for a moment).
            // The shared folder, and the folders set apart in settings.xml; the others are optional.
            List<String> problems = FolderProblems(root);
            bool rootReadable = root.Length > 0 && problems.Count == 0;
            problems.AddRange(FolderProblems(settings.UpdateCacheShare, settings.SharedModulesFolder));
            // SIW and the portable tools, once their folder is readable: signed by their publisher (a missing tool is fine)
            String siw = CheckableFolder(settings.SiwFolder, settings.SiwSourceFolder, rootReadable, problems);
            String tools = CheckableFolder(settings.ToolsFolder, settings.PortableToolsFolder, rootReadable, problems);
            Cursor = Cursors.WaitCursor;
            try
            {
                if (siw != null)
                {
                    String siwProblem = SiwReports.CheckFolder(siw, settings.SiwPublisher);
                    if (siwProblem != null) problems.Add(siwProblem);
                }
                if (tools != null)
                    foreach (PortableTool tool in PortableToolPolicy.All)
                        if (PortableToolReports.Locate(tools, tool, System.IO.File.Exists) != null)
                        {
                            String toolProblem = PortableToolReports.Check(tools, tool);
                            if (toolProblem != null) problems.Add(toolProblem);
                        }
            }
            finally { Cursor = Cursors.Default; }
            if (problems.Count > 0)
            {
                String question = Localization.F("OptionsForm.FoldersUnreachable",
                    "These folders cannot be used from this computer with your account:\n\n{0}\n\nCheck the path and the permissions of the share. Save anyway?",
                    String.Join(Environment.NewLine, problems));
                if (MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }
            settings.WebCheckOnStartup = webCheckBox.Checked;
            settings.OptionsShowAll = showAllCheckBox.Checked;
            settings.BusinessHoursStart = start.ToString(@"hh\:mm");
            settings.BusinessHoursEnd = end.ToString(@"hh\:mm");
            settings.AllowUnsignedModules = unsignedModulesCheckBox.Checked;
            settings.IncludeServers = includeServersCheckBox.Checked;
            settings.UpdatesParallelism = UserSettings.ClampParallelism((int)parallelBox.Value);
            settings.CloseWarningSeconds = CloseWarning.ClampSeconds((int)warnBox.Value);
            settings.CloseWarningPostpone = postponeCheckBox.Checked;
            settings.UserMessageLanguage = MessageLanguages[Math.Max(0, messageLanguageCombo.SelectedIndex)];
            settings.UpdateCredential = accountCombo.SelectedIndex > 0 ? (String)accountCombo.SelectedItem : "";
            settings.RemoteMethod = RemoteRunner.Methods[Math.Max(0, methodCombo.SelectedIndex)];
            settings.Theme = Themes[Math.Max(0, themeCombo.SelectedIndex)];
            bool themeChanged = settings.Theme != UserSettings.Current.Theme;
            settings.Language = Languages[Math.Max(0, languageCombo.SelectedIndex)];
            settings.AutoUpdateAdOnStartup = AutoUpADOnStartCheckBox.Checked;
            settings.CheckUpdatesOnStartup = checkUpdatesCheckBox.Checked;
            settings.ShowStandaloneDeployments = deploymentsCheckBox.Checked;
            settings.StartElevated = elevatedCheckBox.Checked;
            bool languageChanged = settings.Language != UserSettings.Current.Language;

            try
            {
                UserSettings.Save(settings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Localization.F("OptionsForm.SaveFailed", "The options could not be saved:\n{0}", ex.Message),
                                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (languageChanged || themeChanged)
            {
                MessageBox.Show(this, Localization.T("OptionsForm.LanguageRestart", "The new language or theme is used the next time LiteDeploy starts."),
                                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>
        /// The folder whose tools can be checked: the one set apart when it is readable (else its problem is added), or
        /// its place in a readable shared folder when it exists. Null: none.
        /// </summary>
        String CheckableFolder(String apart, String used, bool rootReadable, List<String> problems)
        {
            if (apart.Length > 0)
            {
                List<String> own = FolderProblems(apart);
                problems.AddRange(own);
                return own.Count == 0 ? apart : null;
            }
            return rootReadable && System.IO.Directory.Exists(used) ? used : null;
        }

        /// <summary>A network path (the computers read it too) without invalid characters.</summary>
        static bool IsShare(String path)
        {
            return path.StartsWith(@"\\") && path.Length > 4 && path.IndexOfAny(new[] { '"', '*', '?', '<', '>', '|' }) < 0;
        }
    }
}
