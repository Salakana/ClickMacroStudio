using System.ComponentModel;

namespace ClickMacroStudio;

sealed class MainWindow : Form
{
    readonly List<Profile> profiles;
    readonly Dictionary<Profile, ActiveRun> running = [];
    readonly ListView runningList = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
        HeaderStyle = ColumnHeaderStyle.Nonclickable
    };

    sealed class ActiveRun(string name)
    {
        public CancellationTokenSource Cancellation { get; } = new();
        public ListViewItem Row { get; } = new(new[] { name, "", "", "" });
        public long DueAt { get; set; }
    }
    readonly Dictionary<int, (Profile Profile, Shortcut Shortcut)> registered = [];
    readonly ListBox profileList = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, AutoGenerateColumns = false, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false, BackgroundColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
        EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
    };
    readonly BindingSource steps = new();
    readonly TextBox nameBox = new() { Width = 160 };
    readonly TextBox shortcutBox = new() { Width = 130 };
    readonly NumericUpDown minimumRepeats = new() { Maximum = int.MaxValue, Width = 87 };
    readonly NumericUpDown maximumRepeats = new() { Maximum = int.MaxValue, Width = 87 };
    readonly ComboBox restoreBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 115 };
    readonly TextBox status = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
        ScrollBars = ScrollBars.Vertical, TabStop = false, Height = 50
    };
    readonly Label pointer = new() { AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight };
    readonly Button toggleButton = new() { AutoSize = true };
    readonly System.Windows.Forms.Timer pointerTimer = new() { Interval = 200 };
    Profile? selected;
    bool loading, closing, picking, gridError, profileReadFailed;
    string savedProfiles;
    int nextHotkeyId = 1;

    public MainWindow()
    {
        Text = "Click Macro Studio";
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1230, 640);
        MinimumSize = new Size(820, 480);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(244, 247, 251);
        string initialStatus = "Ready";
        try
        {
            profiles = File.Exists(ProfileStorage.LocalPath) ? ProfileStorage.Read(ProfileStorage.LocalPath) : [];
        }
        catch (Exception e)
        {
            profiles = [];
            profileReadFailed = true;
            initialStatus = $"Could not load profiles: {e.Message}";
        }
        if (profiles.Count == 0) profiles.Add(new Profile());
        savedProfiles = ProfileStorage.Serialize(profiles);

        BuildLayout();
        RestoreProfileList(profiles[0]);
        pointerTimer.Tick += (_, _) =>
        {
            Point p = Cursor.Position;
            pointer.Text = $"Pointer   X {p.X}   Y {p.Y}";
            UpdateCountdowns();
        };
        pointerTimer.Start();
        Shown += (_, _) =>
        {
            string failures = RegisterShortcuts();
            status.Text = failures.Length == 0 ? initialStatus : failures;
        };
    }

    static FlowLayoutPanel Bar() => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
        WrapContents = true, Margin = new Padding(0), Padding = new Padding(0, 4, 0, 4)
    };

    static Label LabelFor(string text) => new()
    {
        Text = text, AutoSize = true, Margin = new Padding(3, 7, 3, 3)
    };

    static void AddButton(FlowLayoutPanel bar, string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => action();
        bar.Controls.Add(button);
    }

    void BuildLayout()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 225));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 136));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var sidebar = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(0, 0, 10, 0) };
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.Controls.Add(LabelFor("Profiles"), 0, 0);
        sidebar.Controls.Add(profileList, 0, 1);
        var profileTools = Bar();
        AddButton(profileTools, "New", AddProfile);
        AddButton(profileTools, "Duplicate", DuplicateProfile);
        AddButton(profileTools, "Delete", DeleteProfile);
        sidebar.Controls.Add(profileTools, 0, 2);
        layout.Controls.Add(sidebar, 0, 0);

        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 6, ColumnCount = 1 };
        for (int row = 0; row < 6; row++)
            editor.RowStyles.Add(new RowStyle(row == 4 ? SizeType.Percent : SizeType.AutoSize, row == 4 ? 100 : 0));

        var properties = Bar();
        restoreBox.DataSource = Enum.GetValues<RestoreKind>();
        properties.Controls.AddRange([
            LabelFor("Name"), nameBox, LabelFor("Shortcut"), shortcutBox,
            LabelFor("Repeat min / max"), minimumRepeats, maximumRepeats,
            LabelFor("Restore"), restoreBox
        ]);
        AddButton(properties, "Capture shortcut", CaptureProfileShortcut);
        editor.Controls.Add(properties, 0, 0);
        editor.Controls.Add(LabelFor("Shortcut example: Ctrl+F9 or Add (Num +). Leave blank to disable. 0 / 0 repeats until stopped."), 0, 1);

        var runBar = Bar();
        toggleButton.Click += (_, _) => { if (selected != null) Toggle(selected); };
        runBar.Controls.Add(toggleButton);
        AddButton(runBar, "Start all", () =>
        {
            foreach (Profile profile in profiles.Where(p => !running.ContainsKey(p)).ToArray())
                Toggle(profile);
        });
        AddButton(runBar, "Stop all", StopAll);
        AddButton(runBar, "Save profiles & apply shortcuts", SaveProfiles);
        AddButton(runBar, "Export profiles", ExportProfiles);
        AddButton(runBar, "Import profiles", ImportProfiles);
        runBar.Controls.Add(pointer);
        editor.Controls.Add(runBar, 0, 2);
        editor.Controls.Add(LabelFor("Steps run top to bottom. Enter delays like 250ms, 2s, 1m 30s, 1h or 1d. Match min and max for a fixed delay."), 0, 3);

        AddChoiceColumn<ActionKind>(nameof(Step.Action), "Action", 150);
        AddChoiceColumn<TargetKind>(nameof(Step.Target), "Target", 100);
        AddTextColumn(nameof(Step.X), "X", 68);
        AddTextColumn(nameof(Step.Y), "Y", 68);
        AddTextColumn(nameof(Step.Width), "Width", 66);
        AddTextColumn(nameof(Step.Height), "Height", 66);
        AddTextColumn(nameof(Step.MinMs), "Min delay", 106);
        AddTextColumn(nameof(Step.MaxMs), "Max delay", 106);
        AddTextColumn(nameof(Step.Key), "Key or chord", 120);
        grid.Columns[grid.Columns.Count - 1].ToolTipText =
            "For KeyPress only. Enter a key such as Space or a combination such as Ctrl+A.";
        AddChoiceColumn<StepPointerReturn>(nameof(Step.ReturnPointer), "Return pointer", 150);
        grid.Columns[grid.Columns.Count - 1].ToolTipText =
            "PreviousPosition restores the pointer to where it was immediately before this step.";
        grid.CellFormatting += (_, e) =>
        {
            if (IsDelayColumn(e.ColumnIndex) && e.Value is int milliseconds)
            {
                e.Value = DelayText.Format(milliseconds);
                e.FormattingApplied = true;
            }
        };
        grid.CellValidating += (sender, e) =>
        {
            if (!grid.IsCurrentCellInEditMode || !IsDelayColumn(e.ColumnIndex) ||
                DelayText.TryParse(e.FormattedValue?.ToString(), out _)) return;
            status.Text = DelayText.InputHint + " Use whole milliseconds, up to 24d 20h 31m 23.647s.";
            e.Cancel = true;
        };
        grid.CellParsing += (_, e) =>
        {
            if (!IsDelayColumn(e.ColumnIndex) || !DelayText.TryParse(e.Value?.ToString(), out int milliseconds))
                return;
            e.Value = milliseconds;
            e.ParsingApplied = true;
        };
        grid.DataSource = steps;
        grid.DataError += (_, e) =>
        {
            gridError = true;
            e.ThrowException = false;
            e.Cancel = true;
            status.Text = "Check the step value. Coordinates and sizes use whole numbers. " + DelayText.InputHint;
        };
        editor.Controls.Add(grid, 0, 4);

        var stepTools = Bar();
        AddButton(stepTools, "Add step", AddStep);
        AddButton(stepTools, "Duplicate step", DuplicateStep);
        AddButton(stepTools, "Remove step", RemoveStep);
        AddButton(stepTools, "Move up", () => MoveStep(-1));
        AddButton(stepTools, "Move down", () => MoveStep(1));
        AddButton(stepTools, "Pick point", () => PickTarget(TargetKind.Point));
        AddButton(stepTools, "Pick area", () => PickTarget(TargetKind.Rectangle));
        AddButton(stepTools, "Capture step key", CaptureStepKey);
        editor.Controls.Add(stepTools, 0, 5);
        layout.Controls.Add(editor, 1, 0);

        var monitor = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        monitor.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        monitor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        monitor.Controls.Add(LabelFor("Running profiles"), 0, 0);
        runningList.Columns.Add("Profile", 230);
        runningList.Columns.Add("Step", 105);
        runningList.Columns.Add("Next action", 235);
        runningList.Columns.Add("Sequences completed", 165);
        monitor.Controls.Add(runningList, 0, 1);
        layout.Controls.Add(monitor, 0, 1);
        layout.SetColumnSpan(monitor, 2);
        layout.Controls.Add(status, 0, 2);
        layout.SetColumnSpan(status, 2);
        profileList.SelectedIndexChanged += (_, _) =>
        {
            if (loading || profileList.SelectedIndex < 0) return;
            Profile next = profiles[profileList.SelectedIndex];
            if (!CommitEditor()) { RestoreProfileList(selected); return; }
            RestoreProfileList(next);
        };
    }

    void AddChoiceColumn<T>(string property, string title, int width) where T : struct, Enum =>
        grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            DataPropertyName = property, HeaderText = title, Width = width,
            SortMode = DataGridViewColumnSortMode.NotSortable, DataSource = Enum.GetValues<T>()
        });

    void AddTextColumn(string property, string title, int width) =>
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            DataPropertyName = property, HeaderText = title, Width = width,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

    bool IsDelayColumn(int index) => index >= 0 &&
        grid.Columns[index].DataPropertyName is nameof(Step.MinMs) or nameof(Step.MaxMs);

    bool CommitEditor()
    {
        if (selected == null) return true;
        gridError = false;
        if (!grid.EndEdit() || gridError)
        {
            status.Text = "Correct the current step value before continuing.";
            return false;
        }
        steps.EndEdit();
        selected.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Untitled profile" : nameBox.Text.Trim();
        selected.Shortcut = shortcutBox.Text.Trim();
        selected.MinRepeats = (int)minimumRepeats.Value;
        selected.MaxRepeats = (int)maximumRepeats.Value;
        selected.Restore = (RestoreKind)restoreBox.SelectedItem!;
        return true;
    }

    void RestoreProfileList(Profile? profile)
    {
        loading = true;
        try
        {
            RefreshRunningLabels();
            if (ReferenceEquals(selected, profile)) return;
            selected = profile;
            if (profile == null) return;
            nameBox.Text = profile.Name;
            shortcutBox.Text = profile.Shortcut;
            minimumRepeats.Value = Math.Max(0, profile.MinRepeats);
            maximumRepeats.Value = Math.Max(0, profile.MaxRepeats);
            restoreBox.SelectedItem = profile.Restore;
            steps.DataSource = new BindingList<Step>(profile.Steps);
            RefreshRunningLabels();
        }
        finally { loading = false; }
    }

    void RefreshRunningLabels()
    {
        bool previous = loading;
        loading = true;
        try
        {
            profileList.BeginUpdate();
            profileList.Items.Clear();
            foreach (Profile profile in profiles)
                profileList.Items.Add(running.ContainsKey(profile) ? $"▶  {profile.Name}" : profile.Name);
            profileList.SelectedIndex = selected == null ? -1 : profiles.IndexOf(selected);
            toggleButton.Text = selected != null && running.ContainsKey(selected) ? "Stop profile" : "Start profile";
        }
        finally
        {
            profileList.EndUpdate();
            loading = previous;
        }
    }

    void AddProfile()
    {
        if (!CommitEditor()) return;
        var profile = new Profile
        {
            Name = "New profile", Shortcut = "",
            Steps = [new Step { Target = TargetKind.Cursor, MinMs = 1000, MaxMs = 1000 }]
        };
        profiles.Add(profile);
        RestoreProfileList(profile);
    }

    void DuplicateProfile()
    {
        if (selected == null || !CommitEditor()) return;
        var profile = selected.Copy();
        profile.Name += " copy";
        profile.Shortcut = "";
        profiles.Add(profile);
        RestoreProfileList(profile);
    }

    void DeleteProfile()
    {
        if (selected == null || !CommitEditor()) return;
        Profile profile = selected;
        if (MessageBox.Show(this, $"Delete {profile.Name}?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        if (running.TryGetValue(profile, out var active)) active.Cancellation.Cancel();
        foreach (int id in registered.Where(entry => entry.Value.Profile == profile).Select(entry => entry.Key).ToArray())
        {
            Native.UnregisterHotKey(Handle, id);
            registered.Remove(id);
        }
        profiles.Remove(profile);
        if (profiles.Count == 0)
            profiles.Add(new Profile { Name = "New profile", Shortcut = "", Steps = [] });
        RestoreProfileList(profiles[0]);
        status.Text = "Save profiles to keep this change.";
    }

    int CurrentStep => grid.CurrentRow?.Index ?? -1;

    void FocusStep(int index)
    {
        if (index >= 0 && index < grid.Rows.Count) grid.CurrentCell = grid.Rows[index].Cells[0];
    }

    void AddStep()
    {
        if (!CommitEditor() || steps.List is not BindingList<Step> list) return;
        list.Add(new Step { Target = TargetKind.Cursor, MinMs = 1000, MaxMs = 1000 });
        FocusStep(list.Count - 1);
    }

    void DuplicateStep()
    {
        int index = CurrentStep;
        if (index < 0 || !CommitEditor() || steps.List is not BindingList<Step> list) return;
        list.Insert(index + 1, list[index].Copy());
        FocusStep(index + 1);
    }

    void RemoveStep()
    {
        int index = CurrentStep;
        if (index < 0 || !CommitEditor() || steps.List is not BindingList<Step> list) return;
        list.RemoveAt(index);
        FocusStep(Math.Min(index, list.Count - 1));
    }

    void MoveStep(int offset)
    {
        int index = CurrentStep;
        if (index < 0 || !CommitEditor() || steps.List is not BindingList<Step> list) return;
        int destination = index + offset;
        if (destination < 0 || destination >= list.Count) return;
        Step step = list[index];
        list.RemoveAt(index);
        list.Insert(destination, step);
        FocusStep(destination);
    }

    void CaptureProfileShortcut()
    {
        if (selected == null || !CommitEditor()) return;
        string? captured = CaptureKey("Capture profile shortcut");
        if (captured == null) return;
        shortcutBox.Text = captured;
        selected.Shortcut = captured;
    }

    void CaptureStepKey()
    {
        if (selected == null || !CommitEditor()) return;
        int index = CurrentStep;
        if (index < 0 || selected.Steps[index].Action != ActionKind.KeyPress)
        {
            status.Text = "Select a KeyPress step first.";
            return;
        }

        string? captured = CaptureKey("Capture step key");
        if (captured == null) return;
        selected.Steps[index].Key = captured;
        steps.ResetItem(index);
    }

    string? CaptureKey(string title)
    {
        if (picking || closing) return null;
        if (running.Count > 0)
        {
            status.Text = "Stop the running profiles before capturing a key.";
            return null;
        }

        picking = true;
        var previousShortcuts = registered.Values.ToArray();
        foreach (int id in registered.Keys) Native.UnregisterHotKey(Handle, id);
        registered.Clear();
        try
        {
            using var dialog = new KeyCaptureDialog(title);
            return dialog.ShowDialog(this) == DialogResult.OK ? dialog.CapturedKey : null;
        }
        finally
        {
            var failures = new List<string>();
            foreach (var entry in previousShortcuts)
            {
                if (!TryRegisterShortcut(entry.Profile, entry.Shortcut))
                    failures.Add(entry.Profile.Name);
            }
            if (failures.Count > 0)
                status.Text = "Could not restore shortcuts for " + string.Join(", ", failures) + ".";
            picking = false;
        }
    }

    void PickTarget(TargetKind target)
    {
        if (picking || selected == null || !CommitEditor()) return;
        int index = CurrentStep;
        if (index < 0)
        {
            status.Text = "Select a mouse step before picking a target.";
            return;
        }
        Step step = selected.Steps[index];
        if (!Playback.UsesPointer(step))
        {
            status.Text = "Select a click or move step to pick a target.";
            return;
        }
        if (running.Count > 0)
        {
            status.Text = "Stop the running profiles before picking a target.";
            return;
        }

        picking = true;
        try
        {
            using var picker = new DesktopPicker(target == TargetKind.Rectangle);
            Hide();
            if (picker.ShowDialog() != DialogResult.OK) return;
            Rectangle selection = picker.Selection;
            step.Target = target;
            step.X = selection.X;
            step.Y = selection.Y;
            if (target == TargetKind.Rectangle)
            {
                step.Width = selection.Width;
                step.Height = selection.Height;
            }
            steps.ResetItem(index);
            FocusStep(index);
            status.Text = target == TargetKind.Rectangle
                ? $"Area set to {selection.Width} × {selection.Height} at X {selection.X}, Y {selection.Y}."
                : $"Point set to X {selection.X}, Y {selection.Y}.";
        }
        finally
        {
            Show();
            Activate();
            picking = false;
        }
    }

    void SaveProfiles()
    {
        if (!CommitEditor()) return;
        try
        {
            PersistProfiles(ProfileStorage.Serialize(profiles));
            RefreshRunningLabels();
            string failures = RegisterShortcuts();
            status.Text = failures.Length == 0 ? "Profiles saved and shortcuts applied." : "Profiles saved. " + failures;
        }
        catch (Exception e) { status.Text = $"Could not save profiles: {ErrorText(e)}"; }
    }

    void PersistProfiles(string contents)
    {
        string? previousPath = profileReadFailed
            ? Path.Combine(Path.GetDirectoryName(ProfileStorage.LocalPath)!, $"profiles.before-recovery-{Guid.NewGuid():N}.json")
            : null;
        ProfileStorage.Write(ProfileStorage.LocalPath, contents, previousPath);
        savedProfiles = contents;
        profileReadFailed = false;
    }

    void ExportProfiles()
    {
        if (!CommitEditor()) return;
        using var dialog = new SaveFileDialog
        {
            Title = "Export Click Macro Studio profiles",
            Filter = "Profile files (*.json)|*.json",
            DefaultExt = "json",
            FileName = "ClickMacroStudio-Profiles.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            OverwritePrompt = true
        };
        picking = true;
        try
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (string.Equals(Path.GetFullPath(dialog.FileName), ProfileStorage.LocalPath, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a separate file for the backup.");
            ProfileStorage.Write(dialog.FileName, profiles);
            status.Text = $"Exported {profiles.Count} profile(s) to {dialog.FileName}.";
        }
        catch (Exception e) { status.Text = $"Could not export profiles: {ErrorText(e)}"; }
        finally { picking = false; }
    }

    void ImportProfiles()
    {
        if (running.Count > 0)
        {
            status.Text = "Stop the running profiles before importing.";
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Import Click Macro Studio profiles",
            Filter = "Profile files (*.json)|*.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        picking = true;
        try
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            List<Profile> imported = ProfileStorage.Read(dialog.FileName);
            if (imported.Count == 0) throw new InvalidDataException("This file contains no profiles.");
            if (MessageBox.Show(this,
                $"Replace the current profiles and any unsaved edits with {imported.Count} imported profile(s)?",
                "Import profiles", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            string previousPath = Path.Combine(Path.GetDirectoryName(ProfileStorage.LocalPath)!,
                $"profiles.before-import-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            string contents = ProfileStorage.Serialize(imported);
            ProfileStorage.Write(ProfileStorage.LocalPath, contents, previousPath);
            savedProfiles = contents;
            profileReadFailed = false;
            grid.CancelEdit();
            profiles.Clear();
            profiles.AddRange(imported);
            RestoreProfileList(profiles[0]);
            string failures = RegisterShortcuts();
            status.Text = $"Imported and saved {imported.Count} profile(s)." +
                (failures.Length == 0 ? "" : " " + failures);
        }
        catch (Exception e) { status.Text = $"Could not import profiles: {ErrorText(e)}"; }
        finally { picking = false; }
    }

    string RegisterShortcuts()
    {
        foreach (int id in registered.Keys) Native.UnregisterHotKey(Handle, id);
        registered.Clear();
        var failures = new List<string>();
        var applied = new HashSet<Shortcut>();
        foreach (Profile profile in profiles.Where(p => !string.IsNullOrWhiteSpace(p.Shortcut)))
        {
            try
            {
                Shortcut shortcut = Shortcut.Parse(profile.Shortcut);
                if (applied.Contains(shortcut))
                    throw new InvalidOperationException($"{profile.Shortcut} is already assigned to another profile");
                if (!TryRegisterShortcut(profile, shortcut))
                    throw new InvalidOperationException($"{profile.Shortcut} is unavailable");
                applied.Add(shortcut);
            }
            catch (Exception e) { failures.Add($"{profile.Name}: {e.Message}"); }
        }
        return string.Join(" | ", failures);
    }

    bool TryRegisterShortcut(Profile profile, Shortcut shortcut)
    {
        int id = NextHotkeyId();
        if (!Native.RegisterHotKey(Handle, id, shortcut.Modifiers | 0x4000, (uint)shortcut.Key))
            return false;
        registered.Add(id, (profile, shortcut));
        return true;
    }

    int NextHotkeyId()
    {
        while (registered.ContainsKey(nextHotkeyId))
            nextHotkeyId = nextHotkeyId == 0xBFFF ? 1 : nextHotkeyId + 1;
        int id = nextHotkeyId;
        nextHotkeyId = nextHotkeyId == 0xBFFF ? 1 : nextHotkeyId + 1;
        return id;
    }

    void Toggle(Profile profile)
    {
        if (closing || picking) return;
        if (running.TryGetValue(profile, out var active)) { active.Cancellation.Cancel(); return; }
        try
        {
            if (profile == selected && !CommitEditor()) return;
            Profile snapshot = profile.Copy();
            Playback.Validate(snapshot);
            var run = new ActiveRun(snapshot.Name);
            running.Add(profile, run);
            runningList.Items.Add(run.Row);
            _ = RunProfile(profile, snapshot, run);
        }
        catch (Exception e) { status.Text = $"Could not start {profile.Name}: {ErrorText(e)}"; }
    }

    async Task RunProfile(Profile profile, Profile snapshot, ActiveRun run)
    {
        CancellationToken token = run.Cancellation.Token;
        Point? origin = null;
        long completed = 0;
        int stepNumber = 0;
        string outcome = "Finished";
        try
        {
            RefreshRunningLabels();
            int limit = Playback.RandomBetween(snapshot.MinRepeats, snapshot.MaxRepeats);
            while (limit == 0 || completed < limit)
            {
                stepNumber = 0;
                foreach (Step step in snapshot.Steps)
                {
                    stepNumber++;
                    int delay = Playback.RandomBetween(step.MinMs, step.MaxMs);
                    run.Row.SubItems[1].Text = $"{stepNumber} / {snapshot.Steps.Count}";
                    run.Row.SubItems[3].Text = limit == 0 ? completed.ToString() : $"{completed} / {limit}";
                    run.DueAt = Environment.TickCount64 + delay;
                    UpdateCountdown(run, Environment.TickCount64);
                    await Task.Delay(Math.Max(1, delay), token);
                    token.ThrowIfCancellationRequested();
                    if (step.Action == ActionKind.KeyPress &&
                        registered.Values.Any(entry => entry.Shortcut == Shortcut.Parse(step.Key)))
                        throw new InvalidOperationException("A key step matches a registered profile shortcut.");
                    if (origin == null && Playback.UsesPointer(step) && step.Target != TargetKind.Cursor)
                        origin = Cursor.Position;
                    Playback.Execute(step, snapshot.Restore);
                }
                completed++;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Stopped"; }
        catch (Exception e)
        {
            outcome = stepNumber == 0 ? ErrorText(e) : $"Step {stepNumber} failed: {ErrorText(e)}";
        }
        finally
        {
            if (snapshot.Restore == RestoreKind.AtEnd && origin is Point original) Cursor.Position = original;
            running.Remove(profile);
            runningList.Items.Remove(run.Row);
            run.Cancellation.Dispose();
            if (!closing)
            {
                RefreshRunningLabels();
                status.Text = $"{snapshot.Name} — {outcome}. Sequences completed: {completed}.";
            }
            else if (running.Count == 0) BeginInvoke((Action)Close);
        }
    }

    void UpdateCountdowns()
    {
        long now = Environment.TickCount64;
        foreach (ActiveRun run in running.Values) UpdateCountdown(run, now);
    }

    static void UpdateCountdown(ActiveRun run, long now)
    {
        var cell = run.Row.SubItems[2];
        string text = run.Cancellation.IsCancellationRequested
            ? "Stopping…"
            : DelayText.Format((int)Math.Max(0, run.DueAt - now));
        if (cell.Text != text) cell.Text = text;
    }

    static string ErrorText(Exception error) => string.IsNullOrWhiteSpace(error.Message)
        ? error.GetType().Name : error.Message;

    void StopAll()
    {
        foreach (var run in running.Values.ToArray()) run.Cancellation.Cancel();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x312 && registered.TryGetValue(message.WParam.ToInt32(), out var target))
        {
            Toggle(target.Profile);
            return;
        }
        base.WndProc(ref message);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        if (!closing)
        {
            try
            {
                if (!CommitEditor())
                {
                    e.Cancel = true;
                    return;
                }
                string contents = ProfileStorage.Serialize(profiles);
                if (!string.Equals(contents, savedProfiles, StringComparison.Ordinal))
                    PersistProfiles(contents);
            }
            catch (Exception error)
            {
                e.Cancel = true;
                status.Text = $"Could not save profiles before closing: {ErrorText(error)}";
                return;
            }
        }
        closing = true;
        if (running.Count > 0)
        {
            e.Cancel = true;
            StopAll();
            return;
        }
        foreach (int id in registered.Keys) Native.UnregisterHotKey(Handle, id);
        registered.Clear();
        pointerTimer.Dispose();
    }
}
