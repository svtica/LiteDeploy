// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    OptionsForm.Designer.cs
// Author:  LiteDeploy contributors
// Date:    2025-05-30
// Purpose: Windows Forms designer part of OptionsForm (layout and controls).
// -----------------------------------------------------------------------------
namespace LiteDeploy
{
    partial class OptionsForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(OptionsForm));
            this.groupBox2 = new System.Windows.Forms.GroupBox();
            this.updatesGroup = new System.Windows.Forms.GroupBox();
            this.themeLabel = new System.Windows.Forms.Label();
            this.themeCombo = new System.Windows.Forms.ComboBox();
            this.hoursLabel = new System.Windows.Forms.Label();
            this.hoursStartBox = new System.Windows.Forms.TextBox();
            this.hoursEndBox = new System.Windows.Forms.TextBox();
            this.parallelLabel = new System.Windows.Forms.Label();
            this.parallelBox = new System.Windows.Forms.NumericUpDown();
            ((System.ComponentModel.ISupportInitialize)(this.parallelBox)).BeginInit();
            this.warnLabel = new System.Windows.Forms.Label();
            this.warnBox = new System.Windows.Forms.NumericUpDown();
            ((System.ComponentModel.ISupportInitialize)(this.warnBox)).BeginInit();
            this.postponeCheckBox = new System.Windows.Forms.CheckBox();
            this.messageLanguageLabel = new System.Windows.Forms.Label();
            this.messageLanguageCombo = new System.Windows.Forms.ComboBox();
            this.unsignedModulesCheckBox = new System.Windows.Forms.CheckBox();
            this.accountLabel = new System.Windows.Forms.Label();
            this.accountCombo = new System.Windows.Forms.ComboBox();
            this.methodLabel = new System.Windows.Forms.Label();
            this.methodCombo = new System.Windows.Forms.ComboBox();
            this.includeServersCheckBox = new System.Windows.Forms.CheckBox();
            this.languageLabel = new System.Windows.Forms.Label();
            this.languageCombo = new System.Windows.Forms.ComboBox();
            this.AutoUpADOnStartCheckBox = new System.Windows.Forms.CheckBox();
            this.deploymentsCheckBox = new System.Windows.Forms.CheckBox();
            this.elevatedCheckBox = new System.Windows.Forms.CheckBox();
            this.checkUpdatesCheckBox = new System.Windows.Forms.CheckBox();
            this.webCheckBox = new System.Windows.Forms.CheckBox();
            this.sharedRootLabel = new System.Windows.Forms.Label();
            this.sharedRootBox = new System.Windows.Forms.TextBox();
            this.sharedRootButton = new System.Windows.Forms.Button();
            this.sharedRootInfo = new System.Windows.Forms.Label();
            this.showAllCheckBox = new System.Windows.Forms.CheckBox();
            this.DirectoryBrowser = new System.Windows.Forms.FolderBrowserDialog();
            this.ApplyButton = new System.Windows.Forms.Button();
            this.cancelButton = new System.Windows.Forms.Button();
            this.groupBox2.SuspendLayout();
            this.SuspendLayout();
            // 
            // groupBox2
            // 
            this.groupBox2.Controls.Add(this.languageLabel);
            this.groupBox2.Controls.Add(this.languageCombo);
            this.groupBox2.Controls.Add(this.themeLabel);
            this.groupBox2.Controls.Add(this.themeCombo);
            this.groupBox2.Controls.Add(this.AutoUpADOnStartCheckBox);
            this.groupBox2.Controls.Add(this.deploymentsCheckBox);
            this.groupBox2.Controls.Add(this.checkUpdatesCheckBox);
            this.groupBox2.Controls.Add(this.webCheckBox);
            this.groupBox2.Controls.Add(this.elevatedCheckBox);
            this.groupBox2.Location = new System.Drawing.Point(12, 12);
            this.groupBox2.Name = "groupBox2";
            this.groupBox2.Size = new System.Drawing.Size(417, 249);
            this.groupBox2.TabIndex = 1;
            this.groupBox2.TabStop = false;
            this.groupBox2.Text = "User";
            // 
            // languageLabel
            // 
            this.languageLabel.AutoSize = true;
            this.languageLabel.Location = new System.Drawing.Point(17, 28);
            this.languageLabel.Name = "languageLabel";
            this.languageLabel.Size = new System.Drawing.Size(58, 13);
            this.languageLabel.TabIndex = 0;
            this.languageLabel.Text = "Language:";
            // 
            // languageCombo
            // 
            this.languageCombo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.languageCombo.FormattingEnabled = true;
            this.languageCombo.Items.AddRange(new object[] {
            "Automatic (Windows display language)",
            "English",
            "Français"});
            this.languageCombo.Location = new System.Drawing.Point(20, 44);
            this.languageCombo.Name = "languageCombo";
            this.languageCombo.Size = new System.Drawing.Size(190, 21);
            this.languageCombo.TabIndex = 1;
            // 
            // AutoUpADOnStartCheckBox
            // 
            this.AutoUpADOnStartCheckBox.Location = new System.Drawing.Point(20, 78);
            this.AutoUpADOnStartCheckBox.Name = "AutoUpADOnStartCheckBox";
            this.AutoUpADOnStartCheckBox.Size = new System.Drawing.Size(379, 30);
            this.AutoUpADOnStartCheckBox.TabIndex = 5;
            this.AutoUpADOnStartCheckBox.Text = "Update the Active Directory computer list when the application starts";
            this.AutoUpADOnStartCheckBox.UseVisualStyleBackColor = true;
            // 
            // deploymentsCheckBox
            // 
            this.deploymentsCheckBox.Location = new System.Drawing.Point(20, 110);
            this.deploymentsCheckBox.Name = "deploymentsCheckBox";
            this.deploymentsCheckBox.Size = new System.Drawing.Size(379, 30);
            this.deploymentsCheckBox.TabIndex = 6;
            this.deploymentsCheckBox.Text = "Show the standalone deployments (file or command through PsExec)";
            this.deploymentsCheckBox.UseVisualStyleBackColor = true;
            // 
            // checkUpdatesCheckBox
            // 
            this.checkUpdatesCheckBox.Location = new System.Drawing.Point(20, 142);
            this.checkUpdatesCheckBox.Name = "checkUpdatesCheckBox";
            this.checkUpdatesCheckBox.Size = new System.Drawing.Size(379, 30);
            this.checkUpdatesCheckBox.TabIndex = 7;
            this.checkUpdatesCheckBox.Text = "Check for updates when the application starts";
            this.checkUpdatesCheckBox.UseVisualStyleBackColor = true;
            // 
            // webCheckBox
            // 
            this.webCheckBox.Location = new System.Drawing.Point(20, 174);
            this.webCheckBox.Name = "webCheckBox";
            this.webCheckBox.Size = new System.Drawing.Size(379, 30);
            this.webCheckBox.TabIndex = 8;
            this.webCheckBox.Text = "Refresh the software versions (winget) when the application starts";
            this.webCheckBox.UseVisualStyleBackColor = true;
            // 
            // elevatedCheckBox
            // 
            this.elevatedCheckBox.Location = new System.Drawing.Point(20, 206);
            this.elevatedCheckBox.Name = "elevatedCheckBox";
            this.elevatedCheckBox.Size = new System.Drawing.Size(379, 30);
            this.elevatedCheckBox.TabIndex = 9;
            this.elevatedCheckBox.Text = "Start as administrator (needed to check or update this computer)";
            this.elevatedCheckBox.UseVisualStyleBackColor = true;
            // 
            // DirectoryBrowser
            // 
            this.DirectoryBrowser.Description = "Select Directory";
            this.DirectoryBrowser.ShowNewFolderButton = false;
            // 
            // ApplyButton
            // 
            this.ApplyButton.Location = new System.Drawing.Point(237, 742);
            this.ApplyButton.Name = "ApplyButton";
            this.ApplyButton.Size = new System.Drawing.Size(93, 23);
            this.ApplyButton.TabIndex = 6;
            this.ApplyButton.Text = "Save";
            this.ApplyButton.UseVisualStyleBackColor = true;
            this.ApplyButton.Click += new System.EventHandler(this.ApplyButton_Click);
            // 
            // cancelButton
            // 
            this.cancelButton.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.cancelButton.Location = new System.Drawing.Point(336, 742);
            this.cancelButton.Name = "cancelButton";
            this.cancelButton.Size = new System.Drawing.Size(93, 23);
            this.cancelButton.TabIndex = 7;
            this.cancelButton.Text = "Cancel";
            this.cancelButton.UseVisualStyleBackColor = true;
            // 
            // showAllCheckBox
            // 
            this.showAllCheckBox.Location = new System.Drawing.Point(15, 742);
            this.showAllCheckBox.Name = "showAllCheckBox";
            this.showAllCheckBox.Size = new System.Drawing.Size(216, 24);
            this.showAllCheckBox.TabIndex = 5;
            this.showAllCheckBox.Text = "Show all settings";
            this.showAllCheckBox.UseVisualStyleBackColor = true;
            // 
            // themeLabel / themeCombo (in groupBox2)
            // 
            this.themeLabel.AutoSize = true;
            this.themeLabel.Location = new System.Drawing.Point(220, 28);
            this.themeLabel.Name = "themeLabel";
            this.themeLabel.Text = "Theme:";
            this.themeCombo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.themeCombo.Items.AddRange(new object[] { "Automatic (Windows)", "Light", "Dark" });
            this.themeCombo.Location = new System.Drawing.Point(223, 44);
            this.themeCombo.Name = "themeCombo";
            this.themeCombo.Size = new System.Drawing.Size(176, 21);
            this.themeCombo.TabIndex = 10;
            // 
            // updatesGroup
            // 
            this.updatesGroup.Controls.Add(this.sharedRootLabel);
            this.updatesGroup.Controls.Add(this.sharedRootBox);
            this.updatesGroup.Controls.Add(this.sharedRootButton);
            this.updatesGroup.Controls.Add(this.sharedRootInfo);
            this.updatesGroup.Controls.Add(this.hoursLabel);
            this.updatesGroup.Controls.Add(this.hoursStartBox);
            this.updatesGroup.Controls.Add(this.hoursEndBox);
            this.updatesGroup.Controls.Add(this.parallelLabel);
            this.updatesGroup.Controls.Add(this.parallelBox);
            this.updatesGroup.Controls.Add(this.warnLabel);
            this.updatesGroup.Controls.Add(this.warnBox);
            this.updatesGroup.Controls.Add(this.postponeCheckBox);
            this.updatesGroup.Controls.Add(this.messageLanguageLabel);
            this.updatesGroup.Controls.Add(this.messageLanguageCombo);
            this.updatesGroup.Controls.Add(this.unsignedModulesCheckBox);
            this.updatesGroup.Controls.Add(this.accountLabel);
            this.updatesGroup.Controls.Add(this.accountCombo);
            this.updatesGroup.Controls.Add(this.methodLabel);
            this.updatesGroup.Controls.Add(this.methodCombo);
            this.updatesGroup.Controls.Add(this.includeServersCheckBox);
            this.updatesGroup.Location = new System.Drawing.Point(12, 267);
            this.updatesGroup.Name = "updatesGroup";
            this.updatesGroup.Size = new System.Drawing.Size(417, 463);
            this.updatesGroup.TabIndex = 3;
            this.updatesGroup.TabStop = false;
            this.updatesGroup.Text = "Software updates";
            this.sharedRootLabel.AutoSize = true;
            this.sharedRootLabel.Location = new System.Drawing.Point(17, 24);
            this.sharedRootLabel.Name = "sharedRootLabel";
            this.sharedRootLabel.Text = "Shared folder of the team (\\\\server\\share, optional):";
            this.sharedRootBox.Location = new System.Drawing.Point(20, 40);
            this.sharedRootBox.Name = "sharedRootBox";
            this.sharedRootBox.Size = new System.Drawing.Size(298, 20);
            this.sharedRootBox.TabIndex = 1;
            this.sharedRootButton.Location = new System.Drawing.Point(324, 38);
            this.sharedRootButton.Name = "sharedRootButton";
            this.sharedRootButton.Size = new System.Drawing.Size(75, 23);
            this.sharedRootButton.TabIndex = 2;
            this.sharedRootButton.Text = "Select";
            this.sharedRootButton.UseVisualStyleBackColor = true;
            this.sharedRootButton.Click += new System.EventHandler(this.sharedRootButton_Click);
            this.sharedRootInfo.Location = new System.Drawing.Point(17, 64);
            this.sharedRootInfo.Name = "sharedRootInfo";
            this.sharedRootInfo.Size = new System.Drawing.Size(384, 42);
            this.hoursLabel.AutoSize = true;
            this.hoursLabel.Location = new System.Drawing.Point(17, 110);
            this.hoursLabel.Name = "hoursLabel";
            this.hoursLabel.Text = "Business hours (Monday to Friday, HH:mm):";
            this.hoursStartBox.Location = new System.Drawing.Point(20, 126);
            this.hoursStartBox.Name = "hoursStartBox";
            this.hoursStartBox.Size = new System.Drawing.Size(60, 20);
            this.hoursStartBox.TabIndex = 14;
            this.hoursEndBox.Location = new System.Drawing.Point(90, 126);
            this.hoursEndBox.Name = "hoursEndBox";
            this.hoursEndBox.Size = new System.Drawing.Size(60, 20);
            this.hoursEndBox.TabIndex = 15;
            this.parallelLabel.AutoSize = true;
            this.parallelLabel.Location = new System.Drawing.Point(17, 329);
            this.parallelLabel.Name = "parallelLabel";
            this.parallelLabel.Text = "Computers processed at the same time (1 to 32):";
            this.parallelBox.Location = new System.Drawing.Point(339, 326);
            this.parallelBox.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.parallelBox.Maximum = new decimal(new int[] { 32, 0, 0, 0 });
            this.parallelBox.Value = new decimal(new int[] { 4, 0, 0, 0 });
            this.parallelBox.Name = "parallelBox";
            this.parallelBox.Size = new System.Drawing.Size(60, 20);
            this.parallelBox.TabIndex = 20;
            this.warnLabel.AutoSize = true;
            this.warnLabel.Location = new System.Drawing.Point(17, 359);
            this.warnLabel.Name = "warnLabel";
            this.warnLabel.Text = "Warn before closing the applications (seconds, 0: no):";
            this.warnBox.Location = new System.Drawing.Point(339, 356);
            this.warnBox.Minimum = new decimal(new int[] { 0, 0, 0, 0 });
            this.warnBox.Maximum = new decimal(new int[] { 900, 0, 0, 0 });
            this.warnBox.Increment = new decimal(new int[] { 30, 0, 0, 0 });
            this.warnBox.Value = new decimal(new int[] { 120, 0, 0, 0 });
            this.warnBox.Name = "warnBox";
            this.warnBox.Size = new System.Drawing.Size(60, 20);
            this.warnBox.TabIndex = 21;
            this.postponeCheckBox.Location = new System.Drawing.Point(20, 382);
            this.postponeCheckBox.Name = "postponeCheckBox";
            this.postponeCheckBox.Size = new System.Drawing.Size(379, 24);
            this.postponeCheckBox.TabIndex = 22;
            this.postponeCheckBox.Text = "The users can postpone the update (Cancel in the warning)";
            this.postponeCheckBox.UseVisualStyleBackColor = true;
            this.messageLanguageLabel.AutoSize = true;
            this.messageLanguageLabel.Location = new System.Drawing.Point(17, 415);
            this.messageLanguageLabel.Name = "messageLanguageLabel";
            this.messageLanguageLabel.Text = "Language of the messages to the users:";
            this.messageLanguageCombo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.messageLanguageCombo.Location = new System.Drawing.Point(20, 431);
            this.messageLanguageCombo.Name = "messageLanguageCombo";
            this.messageLanguageCombo.Size = new System.Drawing.Size(379, 21);
            this.messageLanguageCombo.TabIndex = 23;
            this.unsignedModulesCheckBox.Location = new System.Drawing.Point(20, 156);
            this.unsignedModulesCheckBox.Name = "unsignedModulesCheckBox";
            this.unsignedModulesCheckBox.Size = new System.Drawing.Size(379, 40);
            this.unsignedModulesCheckBox.TabIndex = 16;
            this.unsignedModulesCheckBox.Text = "Run unsigned update modules (tests only: they run as SYSTEM on the computers)";
            this.unsignedModulesCheckBox.UseVisualStyleBackColor = true;
            this.accountLabel.AutoSize = true;
            this.accountLabel.Location = new System.Drawing.Point(17, 202);
            this.accountLabel.Name = "accountLabel";
            this.accountLabel.Text = "Account (Tools > Credentials):";
            this.accountCombo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.accountCombo.Location = new System.Drawing.Point(20, 218);
            this.accountCombo.Name = "accountCombo";
            this.accountCombo.Size = new System.Drawing.Size(379, 21);
            this.accountCombo.TabIndex = 17;
            this.methodLabel.AutoSize = true;
            this.methodLabel.Location = new System.Drawing.Point(17, 250);
            this.methodLabel.Name = "methodLabel";
            this.methodLabel.Text = "Remote method:";
            this.methodCombo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.methodCombo.Location = new System.Drawing.Point(20, 266);
            this.methodCombo.Name = "methodCombo";
            this.methodCombo.Size = new System.Drawing.Size(379, 21);
            this.methodCombo.TabIndex = 18;
            this.includeServersCheckBox.Location = new System.Drawing.Point(20, 296);
            this.includeServersCheckBox.Name = "includeServersCheckBox";
            this.includeServersCheckBox.Size = new System.Drawing.Size(379, 24);
            this.includeServersCheckBox.TabIndex = 19;
            this.includeServersCheckBox.Text = "Include servers (updates and installs)";
            this.includeServersCheckBox.UseVisualStyleBackColor = true;
            //
            // OptionsForm
            // 
            this.AcceptButton = this.ApplyButton;
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.CancelButton = this.cancelButton;
            this.ClientSize = new System.Drawing.Size(445, 777);
            this.Controls.Add(this.showAllCheckBox);
            this.Controls.Add(this.cancelButton);
            this.Controls.Add(this.ApplyButton);
            this.Controls.Add(this.groupBox2);
            this.Controls.Add(this.updatesGroup);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle;
            this.Icon = ((System.Drawing.Icon)(resources.GetObject("$this.Icon")));
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "OptionsForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "Lite Deploy - Options";
            this.Load += new System.EventHandler(this.OptionsForm_Load);
            ((System.ComponentModel.ISupportInitialize)(this.parallelBox)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.warnBox)).EndInit();
            this.groupBox2.ResumeLayout(false);
            this.groupBox2.PerformLayout();
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.GroupBox groupBox2;
        private System.Windows.Forms.Label languageLabel;
        private System.Windows.Forms.ComboBox languageCombo;
        private System.Windows.Forms.CheckBox AutoUpADOnStartCheckBox;
        private System.Windows.Forms.CheckBox deploymentsCheckBox;
        private System.Windows.Forms.CheckBox elevatedCheckBox;
        private System.Windows.Forms.CheckBox checkUpdatesCheckBox;
        private System.Windows.Forms.FolderBrowserDialog DirectoryBrowser;
        private System.Windows.Forms.Button ApplyButton;
        private System.Windows.Forms.Button cancelButton;
        private System.Windows.Forms.Label themeLabel;
        private System.Windows.Forms.ComboBox themeCombo;
        private System.Windows.Forms.GroupBox updatesGroup;
        private System.Windows.Forms.CheckBox webCheckBox;
        private System.Windows.Forms.CheckBox showAllCheckBox;
        private System.Windows.Forms.Label sharedRootLabel;
        private System.Windows.Forms.TextBox sharedRootBox;
        private System.Windows.Forms.Button sharedRootButton;
        private System.Windows.Forms.Label sharedRootInfo;
        private System.Windows.Forms.Label hoursLabel;
        private System.Windows.Forms.TextBox hoursStartBox;
        private System.Windows.Forms.TextBox hoursEndBox;
        private System.Windows.Forms.Label parallelLabel;
        private System.Windows.Forms.NumericUpDown parallelBox;
        private System.Windows.Forms.Label warnLabel;
        private System.Windows.Forms.NumericUpDown warnBox;
        private System.Windows.Forms.CheckBox postponeCheckBox;
        private System.Windows.Forms.Label messageLanguageLabel;
        private System.Windows.Forms.ComboBox messageLanguageCombo;
        private System.Windows.Forms.CheckBox unsignedModulesCheckBox;
        private System.Windows.Forms.Label accountLabel;
        private System.Windows.Forms.ComboBox accountCombo;
        private System.Windows.Forms.Label methodLabel;
        private System.Windows.Forms.ComboBox methodCombo;
        private System.Windows.Forms.CheckBox includeServersCheckBox;
    }
}
