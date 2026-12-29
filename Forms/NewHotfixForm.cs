// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    NewHotfixForm.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: New hotfix: a title, one file with its destination and/or one registry
//          value. Reads the publisher and the version of the file, then writes the
//          folder of the hotfix (HotfixLibrary.Create). For more files or values,
//          the manifest is completed by hand (docs/hotfixes.md).
// -----------------------------------------------------------------------------
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using LiteSuite;

namespace LiteDeploy
{
    public class NewHotfixForm : Form
    {
        readonly String root;
        readonly TextBox titleBox = new TextBox(), idBox = new TextBox(), descriptionBox = new TextBox(), servicesBox = new TextBox();
        readonly TextBox fileBox = new TextBox(), destinationBox = new TextBox(), versionsBox = new TextBox();
        readonly TextBox keyBox = new TextBox(), nameBox = new TextBox(), dataBox = new TextBox();
        readonly ComboBox typeBox = new ComboBox();
        readonly CheckBox createBox = new CheckBox(), view32Box = new CheckBox(), deleteBox = new CheckBox();
        readonly Label fileInfo = new Label();
        readonly Button browseButton = new Button(), okButton = new Button(), cancelButton = new Button();
        bool idTyped, settingId;
        String publisher = "";

        /// <summary>The hotfix written, after OK.</summary>
        public String CreatedId { get; private set; }

        /// <param name="root">Folder of the hotfixes of the team.</param>
        public NewHotfixForm(String root)
        {
            this.root = root;
            Text = Localization.T("NewHotfixForm.Text", "New hotfix");
            ClientSize = new Size(620, 510);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = false;
            ShowInTaskbar = false;

            GroupBox fileGroup = new GroupBox { Text = Localization.T("NewHotfixForm.FileGroup", "File (optional)") };
            fileGroup.SetBounds(12, 134, 596, 148);
            GroupBox registryGroup = new GroupBox { Text = Localization.T("NewHotfixForm.RegistryGroup", "Registry value (optional)") };
            registryGroup.SetBounds(12, 290, 596, 172);

            Row(this, Localization.T("NewHotfixForm.Title", "Title:"), titleBox, 12, 448);
            Row(this, Localization.T("NewHotfixForm.Id", "Folder name:"), idBox, 41, 448);
            Row(this, Localization.T("NewHotfixForm.Description", "Description:"), descriptionBox, 70, 448);
            Row(this, Localization.T("NewHotfixForm.Services", "Services to stop:"), servicesBox, 99, 448);

            Row(fileGroup, Localization.T("NewHotfixForm.File", "File:"), fileBox, 20, 340);
            fileBox.ReadOnly = true;
            browseButton.Text = Localization.T("NewHotfixForm.Browse", "Choose...");
            browseButton.SetBounds(492, 19, 92, 25);
            browseButton.Click += (s, e) => Browse();
            fileInfo.SetBounds(146, 47, 440, 18);
            fileInfo.AutoEllipsis = true;
            Row(fileGroup, Localization.T("NewHotfixForm.Destination", "Destination:"), destinationBox, 68, 438);
            Row(fileGroup, Localization.T("NewHotfixForm.Versions", "Versions to replace:"), versionsBox, 97, 438);
            createBox.Text = Localization.T("NewHotfixForm.Create", "Also put it when the file does not exist");
            createBox.SetBounds(146, 122, 440, 20);
            fileGroup.Controls.AddRange(new Control[] { browseButton, fileInfo, createBox });

            Row(registryGroup, Localization.T("NewHotfixForm.Key", "Key (HKLM):"), keyBox, 20, 438);
            Row(registryGroup, Localization.T("NewHotfixForm.Name", "Name:"), nameBox, 49, 438);
            Row(registryGroup, Localization.T("NewHotfixForm.Type", "Type:"), typeBox, 78, 120);
            typeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            typeBox.Items.AddRange(HotfixPolicy.Types.Cast<object>().ToArray());
            typeBox.SelectedItem = HotfixPolicy.DWord;
            view32Box.Text = Localization.T("NewHotfixForm.View32", "32-bit view");
            view32Box.SetBounds(278, 79, 130, 20);
            deleteBox.Text = Localization.T("NewHotfixForm.Delete", "Delete the value");
            deleteBox.SetBounds(414, 79, 170, 20);
            deleteBox.CheckedChanged += (s, e) => typeBox.Enabled = dataBox.Enabled = !deleteBox.Checked;
            Row(registryGroup, Localization.T("NewHotfixForm.Data", "Data:"), dataBox, 107, 438);
            dataBox.Multiline = true;
            dataBox.AcceptsReturn = true;
            dataBox.ScrollBars = ScrollBars.Vertical;
            dataBox.Height = 54;
            registryGroup.Controls.AddRange(new Control[] { view32Box, deleteBox });

            ToolTip tips = new ToolTip();
            tips.SetToolTip(servicesBox, Localization.T("NewHotfixForm.ServicesTip", "Service names (not the display names), separated by commas. They are stopped before the change and restarted after it."));
            tips.SetToolTip(destinationBox, Localization.T("NewHotfixForm.DestinationTip", "Full path on the computers. It may start with %ProgramFiles%, %ProgramFiles(x86)%, %ProgramData% or %windir%."));
            tips.SetToolTip(versionsBox, Localization.T("NewHotfixForm.VersionsTip", "Versions of the file that may be replaced, separated by commas. Empty: any version."));
            tips.SetToolTip(dataBox, Localization.T("NewHotfixForm.DataTip", "multiString: one text per line. Never a password or a key: everyone who can read the shared folder can read the manifest."));

            okButton.Text = Localization.T("NewHotfixForm.Ok", "Create");
            okButton.SetBounds(422, 473, 90, 25);
            okButton.Click += (s, e) => Create();
            cancelButton.Text = Localization.T("Prompt.Cancel", "Cancel");
            cancelButton.DialogResult = DialogResult.Cancel;
            cancelButton.SetBounds(518, 473, 90, 25);
            CancelButton = cancelButton;
            Controls.AddRange(new Control[] { fileGroup, registryGroup, okButton, cancelButton });

            titleBox.TextChanged += (s, e) => { if (!idTyped) { settingId = true; idBox.Text = HotfixPolicy.IdFrom(titleBox.Text); settingId = false; } };
            idBox.TextChanged += (s, e) => { if (!settingId) idTyped = idBox.Text.Length > 0; };
            Theme.Apply(this);
        }

        static void Row(Control parent, String text, Control box, int y, int width)
        {
            Label label = new Label { Text = text, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
            int x = parent is Form ? 12 : 8;
            label.SetBounds(x, y, 136, 22);
            box.SetBounds(parent is Form ? 160 : 146, y, width, 23);
            parent.Controls.Add(label);
            parent.Controls.Add(box);
        }

        void Browse()
        {
            using (OpenFileDialog d = new OpenFileDialog { Title = Text })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { ReadFile(d.FileName); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void ReadFile(String path)
        {
            AuthenticodeResult r = AuthenticodeVerifier.Verify(path);
            publisher = r.Status == AuthenticodeStatus.Valid ? HotfixPolicy.PublisherOf(r.SignerSubject) : "";
            String version = FileVersionInfo.GetVersionInfo(path).FileVersion;
            fileBox.Text = path;
            fileInfo.Text = Localization.F("NewHotfixForm.FileInfo", "Version {0}, signed by {1}", String.IsNullOrEmpty(version) ? "-" : version, publisher.Length == 0 ? "-" : publisher);
            if (publisher.Length == 0 && HotfixPolicy.IsProgramFile(path))
                MessageBox.Show(this, Localization.F("NewHotfixForm.NotSigned", "{0} has no valid signature (or its publisher cannot be read): a program file must be signed.", Path.GetFileName(path)), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        static String[] Split(String text)
        {
            return text.Split(',', ';').Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        }

        // Throws FormatException when a field is refused (the manifest itself is checked by HotfixLibrary.Create)
        HotfixManifest Manifest()
        {
            HotfixManifest m = new HotfixManifest { Id = idBox.Text.Trim(), Title = titleBox.Text.Trim(), Description = descriptionBox.Text.Trim() };
            m.Services.AddRange(Split(servicesBox.Text));
            if (fileBox.Text.Length > 0)
            {
                String name = Path.GetFileName(fileBox.Text), destination = destinationBox.Text.Trim();
                // A folder: the file keeps its name
                if (destination.EndsWith("\\", StringComparison.Ordinal)) destination += name;
                HotfixFile f = new HotfixFile { Source = name, Destination = destination, Publisher = publisher, CreateIfMissing = createBox.Checked };
                f.ExpectedVersions.AddRange(Split(versionsBox.Text));
                m.Files.Add(f);
            }
            else if (destinationBox.Text.Trim().Length > 0) throw new FormatException(Localization.T("NewHotfixForm.NoFile", "Choose the file of this destination."));
            if (keyBox.Text.Trim().Length > 0)
            {
                String key = keyBox.Text.Trim().TrimEnd('\\'), problem = null;
                if (!key.StartsWith("HK", StringComparison.OrdinalIgnoreCase)) key = "HKLM\\" + key;
                HotfixRegistryValue v = new HotfixRegistryValue { Key = key, Name = nameBox.Text.Trim(), View = view32Box.Checked ? 32 : 64 };
                if (!deleteBox.Checked)
                {
                    String type = (String)typeBox.SelectedItem;
                    String[] lines = dataBox.Lines.Where(l => l.Length > 0).ToArray();
                    v.Value = HotfixPolicy.MakeData(type, type == HotfixPolicy.MultiString ? lines : new[] { dataBox.Text }, out problem);
                    if (v.Value == null) throw new FormatException(v.Text + ": " + problem);
                }
                m.Registry.Add(v);
            }
            else if (nameBox.Text.Trim().Length > 0 || dataBox.Text.Length > 0) throw new FormatException(Localization.T("NewHotfixForm.NoKey", "Type the registry key of this value."));
            return m;
        }

        void Create()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                HotfixManifest m = Manifest();
                HotfixLibrary.Create(root, m, m.Files.Count > 0 ? fileBox.Text : null);
                CreatedId = m.Id;
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Cursor = Cursors.Default; }
        }
    }
}
