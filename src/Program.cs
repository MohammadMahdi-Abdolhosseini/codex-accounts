using System.Diagnostics;
using System.Text.RegularExpressions;

static class Program
{
    [STAThread]
    static void Main()
    {
        const string instance = @"Local\CodexAccounts.Instance";
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, instance + ".Activate");
        using var gate = new Mutex(false, instance);
        try
        {
            if (!gate.WaitOne(0))
            {
                wake.Set();
                return;
            }
        }
        catch (AbandonedMutexException) { }

        try
        {
            ApplicationConfiguration.Initialize();
            using var window = new Switcher();
            using var activation = new System.Windows.Forms.Timer { Interval = 120 };
            activation.Tick += (_, _) =>
            {
                if (!wake.WaitOne(0)) return;
                if (window.WindowState == FormWindowState.Minimized)
                {
                    window.WindowState = FormWindowState.Normal;
                }
                window.Activate();
            };
            activation.Start();
            Application.Run(window);
        }
        finally { gate.ReleaseMutex(); }
    }
}

sealed class Switcher : Form
{
    static readonly Color Purple = Color.FromArgb(109, 77, 226);
    static readonly Color Ink = Color.FromArgb(242, 240, 250);
    static readonly Color Canvas = Color.FromArgb(20, 19, 27);
    static readonly Color Surface = Color.FromArgb(33, 31, 44);
    static readonly Color Muted = Color.FromArgb(176, 171, 195);
    static readonly Color Mint = Color.FromArgb(89, 226, 189);
    readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };
    readonly ToolTip tips = new();
    AuthTool.Release? available;
    Version? appUpdate;
    static readonly Version AppVersion = typeof(Switcher).Assembly.GetName().Version!;
    static readonly HttpClient Updates = new() { Timeout = TimeSpan.FromSeconds(10) };
    const string Releases = "https://github.com/MohammadMahdi-Abdolhosseini/codex-accounts/releases";
    DateTime nextLive = DateTime.MinValue;
    DateTime nextUpdate = DateTime.MinValue;
    readonly AuthTool tool = new();
    readonly ListBox accounts = new() { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 62, BorderStyle = BorderStyle.None };
    readonly Label status = new() { AutoEllipsis = true, Dock = DockStyle.Fill };
    readonly Label identity = new() { AutoSize = true, MaximumSize = new Size(480, 0), Font = new Font("Segoe UI", 13, FontStyle.Bold) };
    readonly Label activeBadge = new() { Text = "✓ ACTIVE", AutoSize = true };
    readonly Label metadata = new() { AutoSize = true };
    readonly RestartToggle restart = new();
    readonly ProgressBar loading = new() { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 28, Width = 70, Height = 6, Visible = false, Anchor = AnchorStyles.Right };
    readonly Button activate = new() { Text = "Switch account" };
    readonly Button add = new PlusButton() { Text = "+", AccessibleName = "Add account" };
    readonly Button update = new DownloadButton() { AccessibleName = "Download update", Visible = false };
    readonly Limit primary = new("5-hour limit", "bolt");
    readonly Limit weekly = new("Weekly limit", "calendar");
    bool busy;
    bool refreshAfterActivation;
    readonly ContextMenuStrip updateMenu = new() { ShowImageMargin = false };
    bool previewUpdate;
    Account? Selected => accounts.SelectedItem as Account;

    public Switcher()
    {
        Text = "Codex Accounts";
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Control | Keys.Shift | Keys.U)) return;
            previewUpdate = !previewUpdate;
            tips.SetToolTip(update, "Updates");
            Render();
            e.SuppressKeyPress = true;
        };
        if (Environment.GetEnvironmentVariable("CODEX_SWITCHER_LAUNCHER") is { } exe)
            Icon = Icon.ExtractAssociatedIcon(exe);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(850, 540);
        MinimumSize = new Size(810, 565);
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Canvas;
        accounts.BackColor = Surface;
        metadata.ForeColor = Muted;
        updateMenu.BackColor = Surface;
        updateMenu.ForeColor = Ink;
        status.ForeColor = Muted;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Margin = Padding.Empty;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 3 };
        foreach (int height in new[] { 90, 0, 40 })
            root.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        Controls.Add(root);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(42, 37, 59),
            ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 14), Padding = new Padding(16, 0, 10, 0) };
        header.ColumnStyles.Add(new(SizeType.Absolute, 68));
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.Absolute, 46));
        header.RowStyles.Add(new(SizeType.Percent, 100));
        using var iconStream = typeof(Switcher).Assembly.GetManifestResourceStream("CodexAccounts.AppIcon")!;
        using var originalIcon = Image.FromStream(iconStream);
        var image = new Bitmap(originalIcon);
        header.Controls.Add(new PictureBox { Image = image, Size = new Size(56, 56), SizeMode = PictureBoxSizeMode.Zoom,
            Anchor = AnchorStyles.Left, Margin = Padding.Empty }, 0, 0);
        Disposed += (_, _) => image.Dispose();
        header.Controls.Add(new Label { Text = "Codex Accounts", Dock = DockStyle.Fill, ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Font = new Font("Segoe UI", 23, FontStyle.Bold), Margin = Padding.Empty }, 1, 0);
        Style(update, false);
        update.AutoSize = false;
        update.Size = new Size(46, 46);
        update.Padding = Padding.Empty;
        update.Margin = Padding.Empty;
        update.Anchor = AnchorStyles.None;
        tips.SetToolTip(update, "Updates");
        header.Controls.Add(update, 2, 0);
        root.Controls.Add(header);
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        split.ColumnStyles.Add(new(SizeType.Percent, 41));
        split.ColumnStyles.Add(new(SizeType.Percent, 59));
        root.Controls.Add(split);
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(16), Margin = new Padding(0, 0, 6, 0), RowCount = 2 };
        left.RowStyles.Add(new(SizeType.Absolute, 43));
        left.RowStyles.Add(new(SizeType.Percent, 100));
        var listHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        listHeader.ColumnStyles.Add(new(SizeType.Percent, 100));
        listHeader.ColumnStyles.Add(new(SizeType.AutoSize));
        var accountsTitle = new Label { Text = "Accounts", Font = new Font("Segoe UI", 11, FontStyle.Bold),
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(23, 0, 0, 0), Margin = Padding.Empty };
        accountsTitle.Paint += (_, e) => DrawGlyph(e.Graphics, "user", 0, (accountsTitle.Height - 16) / 2, Muted);
        listHeader.Controls.Add(accountsTitle);
        Style(add, false);
        add.Anchor = AnchorStyles.Right;
        add.AutoSize = false;
        add.Size = new Size(34, 34);
        add.Padding = Padding.Empty;
        add.Margin = Padding.Empty;
        add.Font = new Font("Segoe UI", 15);
        tips.SetToolTip(add, "Add account");
        listHeader.Controls.Add(add);
        left.Controls.Add(listHeader);
        accounts.Margin = Padding.Empty;
        left.Controls.Add(accounts);
        split.Controls.Add(left);
        var card = new BufferedTable { ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill,
            BackColor = Surface, Padding = new Padding(24, 20, 24, 16), Margin = new Padding(6, 0, 0, 0), AutoScroll = true };
        split.Controls.Add(card);
        Style(activate, true);
        activate.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        activate.Padding = new Padding(26, 0, 8, 0);
        activate.Paint += (_, e) => DrawGlyph(e.Graphics, "switch", 10, (activate.Height - 16) / 2, Color.White);
        var identityRow = new TableLayoutPanel { Width = 390, Height = 49, ColumnCount = 2, Margin = Padding.Empty };
        identityRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        identityRow.ColumnStyles.Add(new(SizeType.AutoSize));
        identity.Dock = DockStyle.Fill;
        identity.Margin = Padding.Empty;
        identity.Padding = new Padding(23, 0, 0, 0);
        identity.Paint += (_, e) => DrawGlyph(e.Graphics, "user", 0, (identity.Height - 16) / 2, Muted);
        activeBadge.Margin = Padding.Empty;
        identity.AutoEllipsis = true;
        identity.TextAlign = ContentAlignment.MiddleLeft;
        identity.UseCompatibleTextRendering = false;
        activeBadge.Anchor = AnchorStyles.Right;
        activeBadge.Padding = new Padding(8, 4, 8, 4);
        activeBadge.BackColor = Color.FromArgb(31, 78, 70);
        activeBadge.ForeColor = Mint;
        identityRow.Controls.Add(identity);
        identityRow.Controls.Add(activeBadge);
        var switchRow = new TableLayoutPanel { Width = 390, Height = 48, ColumnCount = 2, Margin = Padding.Empty };
        switchRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        switchRow.ColumnStyles.Add(new(SizeType.AutoSize));
        restart.Anchor = AnchorStyles.Left;
        activate.Anchor = AnchorStyles.Right;
        switchRow.Controls.Add(restart);
        switchRow.Controls.Add(activate);
        metadata.Margin = new Padding(0, 0, 0, 16);
        metadata.Padding = new Padding(23, 0, 0, 0);
        metadata.Paint += (_, e) => DrawGlyph(e.Graphics, "card", 0, (metadata.Height - 16) / 2, Muted);
        activate.Margin = Padding.Empty;
        restart.Margin = Padding.Empty;
        primary.Margin = weekly.Margin = new Padding(0, 0, 0, 8);
        switchRow.Margin = new Padding(0, 10, 0, 0);
        card.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var control in new Control[] { identityRow, metadata, primary, weekly, switchRow })
        {
            card.RowStyles.Add(new(SizeType.AutoSize));
            control.Dock = DockStyle.Top;
            card.Controls.Add(control);
        }
        card.RowStyles.Add(new(SizeType.Percent, 100));
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.Absolute, 90));
        footer.Controls.Add(status);
        footer.Controls.Add(loading);
        root.Controls.Add(footer);

        accounts.DrawItem += DrawAccount;
        accounts.SelectedIndexChanged += (_, _) => Render();
        Shown += async (_, _) =>
        {
            await Work(async () =>
            {
                if (tool.Find() is null)
                {
                    status.Text = "Installing codex-auth…";
                    await tool.Install(await tool.Latest());
                }
                await Reload();
            });
            await RefreshInBackground();
        };
        Activated += (_, _) => refreshAfterActivation = true;
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) updateMenu.Close();
        };
        clock.Tick += async (_, _) =>
        {
            Render();
            if (WindowState == FormWindowState.Minimized || busy || nextLive == DateTime.MinValue) return;
            bool focused = refreshAfterActivation;
            refreshAfterActivation = false;
            await RefreshInBackground(windowFocused: focused);
        };
        clock.Start();
        Disposed += (_, _) => { clock.Dispose(); tips.Dispose(); updateMenu.Dispose(); };
        add.Click += async (_, _) => await Work(async () =>
        {
            status.Text = "Finish signing in in your browser.";
            await tool.Login();
            await Reload();
            nextLive = DateTime.UtcNow;
        });
        update.Click += (_, _) =>
        {
            updateMenu.Close();
            var menu = updateMenu;
            while (menu.Items.Count > 0) menu.Items[0].Dispose();
            if (appUpdate is { } version)
                menu.Items.Add($"Download Codex Accounts {version.ToString(3)}", null, (_, _) =>
                    Launch($"{Releases}/download/v{version.ToString(3)}/CodexAccounts.exe"));
            else if (previewUpdate)
                menu.Items.Add("Download Codex Accounts · preview").Enabled = false;
            if (available is { } release)
                menu.Items.Add($"Install codex-auth {release.Version}", null, async (_, _) => await Work(async () =>
                {
                    status.Text = $"Installing codex-auth {release.Version}…";
                    await tool.Install(release);
                    available = null;
                    await Reload();
                    status.Text = $"Installed codex-auth {release.Version}.";
                }));
            else if (previewUpdate)
                menu.Items.Add("Install codex-auth · preview").Enabled = false;
            if (menu.Items.Count > 0) menu.Show(update, new Point(update.Width, update.Height), ToolStripDropDownDirection.BelowLeft);
        };
        activate.Click += async (_, _) =>
        {
            if (Selected is not { Active: false } account) return;
            await Work(async () =>
            {
                bool closed = false;
                if (restart.Checked)
                {
                    status.Text = "Waiting for Codex to close…";
                    bool wasRunning = Desktop.IsRunning();
                    while (Desktop.IsRunning())
                    {
                        if (await Task.Run(Desktop.IsIdle))
                        {
                            if (await Desktop.CloseIdle()) break;
                            continue;
                        }
                        if (MessageBox.Show(this,
                            "Codex has work in progress or its activity could not be verified. Stop the work in Codex, then select Retry to switch.",
                            Text, MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry)
                        {
                            status.Text = "Switch cancelled.";
                            return;
                        }
                    }
                    closed = wasRunning;
                }
                Account switched;
                try { switched = await tool.Switch(account); }
                finally { if (closed) Desktop.Open(); }
                await Reload();
                nextLive = DateTime.UtcNow;
                status.Text = closed ? $"Switched to {switched.Email}. Restart requested."
                    : $"Switched to {switched.Email}. Reopen Codex if it is still running.";
            });
        };
        FormClosing += (_, e) => { if (busy) e.Cancel = true; };
        Render();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int enabled, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int enabled = 1;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            _ = DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
    }

    static void Launch(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    static void Style(Button b, bool primary)
    {
        b.AutoSize = true;
        b.Height = 35;
        b.Padding = new Padding(8, 0, 8, 0);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = primary ? Purple : Color.FromArgb(49, 45, 68);
        b.ForeColor = Ink;
        b.Cursor = Cursors.Hand;
    }

    void DrawAccount(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || accounts.Items[e.Index] is not Account a) return;
        bool selected = e.State.HasFlag(DrawItemState.Selected);
        using var fill = new SolidBrush(selected ? Color.FromArgb(57, 47, 86) : Surface);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (a.Active)
        {
            using var stripe = new SolidBrush(Mint);
            e.Graphics.FillRectangle(stripe, e.Bounds.X, e.Bounds.Y + 6, 3, e.Bounds.Height - 12);
        }
        var title = new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 7, Math.Max(0, e.Bounds.Width - (a.Active ? 105 : 23)), 23);
        TextRenderer.DrawText(e.Graphics, a.Alias.Length == 0 ? a.Email : a.Alias, Font, title, Ink, TextFormatFlags.EndEllipsis);
        var subtitle = new Rectangle(title.X, title.Y + 24, title.Width, 20);
        string label = a.Plan;
        if (a.Alias.Length > 0) label += $" · {a.Email}";
        TextRenderer.DrawText(e.Graphics, label, Font, subtitle, Muted, TextFormatFlags.EndEllipsis);
        if (a.Active)
        {
            var badge = new Rectangle(e.Bounds.Right - 83, e.Bounds.Y + 19, 72, 24);
            using var badgeFill = new SolidBrush(Color.FromArgb(31, 78, 70));
            e.Graphics.FillRectangle(badgeFill, badge);
            DrawGlyph(e.Graphics, "check", badge.Left + 4, badge.Top + 4, Mint);
            TextRenderer.DrawText(e.Graphics, "ACTIVE", Font, Rectangle.FromLTRB(badge.Left + 18, badge.Top, badge.Right, badge.Bottom), Mint,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        e.DrawFocusRectangle();
    }

    async Task Work(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        status.Text = "Loading…";
        Render();
        try { await action(); }
        catch (Exception error)
        {
            status.Text = error.Message;
            tips.SetToolTip(status, error.Message);
        }
        finally { busy = false; Render(); }
    }

    async Task Reload(bool online = false)
    {
        string? key = Selected?.Key;
        var rows = await tool.List(online);
        accounts.BeginUpdate();
        try
        {
            accounts.Items.Clear();
            accounts.Items.AddRange(rows);
            accounts.SelectedItem = rows.FirstOrDefault(a => a.Key == key) ?? rows.FirstOrDefault(a => a.Active) ?? rows.FirstOrDefault();
        }
        finally { accounts.EndUpdate(); }
        status.Text = $"codex-auth {await tool.Version()}  ·  {rows.Length} saved  ·  {(online ? "Live refresh requested" : "Local data")}";
        Render();
    }

    async Task RefreshInBackground(bool windowFocused = false)
    {
        if (busy || WindowState == FormWindowState.Minimized || tool.Find() is null) return;
        var now = DateTime.UtcNow;
        bool usageDue = now >= nextLive;
        bool updateDue = now >= nextUpdate;
        if (!usageDue && !updateDue && !windowFocused) return;
        busy = true;
        string priorStatus = status.Text;
        status.Text = usageDue ? "Refreshing usage…" : "Checking accounts and updates…";
        Render();
        try
        {
            if (usageDue)
            {
                nextLive = now.AddMinutes(5);
                try { await Reload(true); }
                catch (Exception) { status.Text = "Live usage unavailable. Showing saved details."; }
            }
            else if (windowFocused)
            {
                try { await Reload(); }
                catch (Exception) { status.Text = "Could not reload saved accounts."; }
            }
            if (updateDue)
            {
                nextUpdate = now.AddHours(1);
                try
                {
                    var release = await tool.Latest();
                    var installed = await tool.Version();
                    available = Version.Parse(release.Version) > Version.Parse(installed) ? release : null;

                }
                catch (Exception) { nextUpdate = now.AddMinutes(15); }
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get,
                        "https://api.github.com/repos/MohammadMahdi-Abdolhosseini/codex-accounts/releases/latest");
                    request.Headers.UserAgent.ParseAdd("CodexAccounts/" + AppVersion.ToString(3));
                    using var response = await Updates.SendAsync(request);
                    response.EnsureSuccessStatusCode();
                    using var release = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    string tag = release.RootElement.Field("tag_name").Text();
                    appUpdate = Version.TryParse(tag.TrimStart('v'), out var version) && version.Build >= 0
                        && version > new Version(AppVersion.Major, AppVersion.Minor, AppVersion.Build)
                        && release.RootElement.Field("assets").EnumerateArray().Any(asset =>
                            asset.Field("name").Text() == "CodexAccounts.exe") ? version : null;
                }
                catch (Exception) { nextUpdate = now.AddMinutes(15); }
            }
        }
        finally { if (!usageDue && !windowFocused) status.Text = priorStatus; busy = false; Render(); }
    }

    static string Remaining(string value)
    {
        if (!DateTimeOffset.TryParse(value, out var end)) return "Time unavailable";
        var left = end - DateTimeOffset.Now;
        if (left <= TimeSpan.Zero) return "Due now";
        if (left.TotalDays >= 1) return $"{left.Days}d {left.Hours}h";
        if (left.TotalHours >= 1) return $"{left.Hours}h {left.Minutes}m";
        return left.TotalMinutes >= 1 ? $"{left.Minutes}m" : "<1m";
    }

    void Render()
    {
        var a = Selected;
        add.Enabled = !busy && tool.Find() is not null;
        update.Visible = previewUpdate || available is not null || appUpdate is not null;
        update.Enabled = !busy;
        activate.Visible = restart.Visible = a is { Active: false };
        activate.Text = busy ? "Please wait…" : "Switch account";
        activate.ForeColor = Color.White;
        activate.FlatAppearance.MouseOverBackColor = Color.FromArgb(86, 54, 199);
        activate.FlatAppearance.MouseDownBackColor = Color.FromArgb(72, 43, 175);
        loading.Visible = busy;
        identity.Text = a?.Email ?? "Select an account";
        metadata.Text = a is null ? "Add an account to see its plan and usage." :
            $"{a.Plan}  ·  Expires in {Remaining(a.PlanExpiry)}";
        activeBadge.Visible = a?.Active == true;
        tips.SetToolTip(metadata, a is null ? "" : $"Plan expiration: {a.PlanExpiry}");
        primary.Set(a?.PrimaryUsage);
        weekly.Set(a?.SecondaryUsage);
    }

    sealed class RestartToggle : CheckBox
    {
        internal RestartToggle()
        {
            Text = "Restart Codex";
            AccessibleName = "Restart Codex after switching accounts";
            Checked = true;
            Size = new Size(156, 32);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            CheckedChanged += (_, _) => Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Surface);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var track = new SolidBrush(Checked ? Purple : Color.FromArgb(70, 65, 92));
            using var thumb = new SolidBrush(Color.White);
            e.Graphics.FillEllipse(track, 0, 7, 18, 18);
            e.Graphics.FillEllipse(track, 17, 7, 18, 18);
            e.Graphics.FillRectangle(track, 9, 7, 17, 18);
            e.Graphics.FillEllipse(thumb, Checked ? 18 : 3, 10, 12, 12);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(45, 0, Width - 45, Height),
                Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
        }
    }

    sealed class BufferedTable : TableLayoutPanel
    {
        internal BufferedTable() => SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    sealed class DownloadButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var bounds = ClientRectangle;
            e.Graphics.Clear(Enabled && bounds.Contains(PointToClient(MousePosition))
                ? Color.FromArgb(75, 66, 104) : BackColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(Enabled ? Ink : Muted, 2);
            int x = bounds.Width / 2, y = bounds.Height / 2;
            e.Graphics.DrawLine(pen, x, y - 10, x, y + 3);
            e.Graphics.DrawLines(pen, [new Point(x - 5, y - 2), new Point(x, y + 3), new Point(x + 5, y - 2)]);
            e.Graphics.DrawLines(pen, [new Point(x - 9, y + 4), new Point(x - 9, y + 9),
                new Point(x + 9, y + 9), new Point(x + 9, y + 4)]);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -3, -3));
        }
    }

    sealed class PlusButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var bounds = ClientRectangle;
            var pointer = PointToClient(MousePosition);
            e.Graphics.Clear(Enabled && bounds.Contains(pointer) ? Color.FromArgb(66, 59, 91) : BackColor);
            using var pen = new Pen(Enabled ? Ink : Muted, 2);
            int x = bounds.Width / 2, y = bounds.Height / 2;
            e.Graphics.DrawLine(pen, x - 5, y, x + 5, y);
            e.Graphics.DrawLine(pen, x, y - 5, x, y + 5);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -3, -3));
        }
    }

    static void DrawGlyph(Graphics graphics, string name, int x, int y, Color color)
    {
        var state = graphics.Save();
        try
        {
            graphics.TranslateTransform(x, y);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(color, 1.5f)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round,
                LineJoin = System.Drawing.Drawing2D.LineJoin.Round
            };
            void Line(params Point[] points) => graphics.DrawLines(pen, points);
            switch (name)
            {
                case "user":
                    graphics.DrawEllipse(pen, 5, 1, 6, 6);
                    graphics.DrawArc(pen, 2, 9, 12, 9, 180, 180);
                    break;
                case "card":
                    graphics.DrawRectangle(pen, 1, 3, 14, 10);
                    Line(new(1, 7), new(15, 7));
                    break;
                case "bolt":
                    Line(new(9, 1), new(3, 9), new(8, 9), new(7, 15), new(13, 7), new(8, 7), new(9, 1));
                    break;
                case "calendar":
                    graphics.DrawRectangle(pen, 2, 3, 12, 11);
                    Line(new(2, 7), new(14, 7));
                    Line(new(5, 1), new(5, 5));
                    Line(new(11, 1), new(11, 5));
                    break;
                case "clock":
                    graphics.DrawEllipse(pen, 2, 2, 12, 12);
                    Line(new(8, 4), new(8, 8), new(11, 9));
                    break;
                case "check":
                    Line(new(3, 8), new(6, 11), new(13, 4));
                    break;
                case "restart":
                    graphics.DrawArc(pen, 2, 2, 12, 12, -55, 295);
                    Line(new(14, 2), new(14, 7), new(9, 7));
                    break;
                case "switch":
                    Line(new(2, 5), new(14, 5), new(11, 2));
                    Line(new(14, 11), new(2, 11), new(5, 14));
                    break;
            }
        }
        finally { graphics.Restore(state); }
    }

    sealed class Limit : Panel
    {
        readonly string title;
        readonly string glyph;
        double? remaining;
        string countdown = "";
        string scheduled = "";
        double displayed;
        readonly Font labelFont = new("Segoe UI", 10, FontStyle.Bold);
        readonly Font metricFont = new("Segoe UI", 17, FontStyle.Bold);
        readonly System.Windows.Forms.Timer motion = new() { Interval = 16 };
        internal Limit(string title, string glyph)
        {
            this.title = title;
            this.glyph = glyph;
            Size = new Size(370, 78);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Surface;
            motion.Tick += (_, _) =>
            {
                double target = remaining ?? 0;
                displayed += (target - displayed) * 0.19;
                if (Math.Abs(target - displayed) < 0.25) { displayed = target; motion.Stop(); }
                Invalidate();
            };
            Disposed += (_, _) => { motion.Dispose(); metricFont.Dispose(); labelFont.Dispose(); };
        }

        internal void Set(string? source)
        {
            var match = Regex.Match(source ?? "", @"^([\d.,]+)% used.* · resets (.+)$");
            remaining = match.Success && double.TryParse(match.Groups[1].Value, out var used)
                ? Math.Clamp(100 - used, 0, 100) : null;
            string next = remaining.HasValue ? "Reset time unavailable" : "Usage unavailable";
            string date = "";
            if (remaining.HasValue && DateTimeOffset.TryParse(match.Groups[2].Value, out var reset))
            {
                var local = reset.ToLocalTime();
                next = reset <= DateTimeOffset.Now ? "Reset due" : $"Resets in {Remaining(match.Groups[2].Value)}";
                date = $"{local:ddd, MMM d} · {local.ToString("t")}";
            }
            bool changed = next != countdown || date != scheduled;
            countdown = next;
            scheduled = date;
            AccessibleDescription = string.Join(". ", new[] { countdown, scheduled }.Where(text => text.Length > 0));
            if (Math.Abs((remaining ?? 0) - displayed) >= 0.25)
            {
                if (!motion.Enabled) motion.Start();
            }
            else { displayed = remaining ?? 0; motion.Stop(); }
            AccessibleName = remaining.HasValue ? $"{title}, {remaining:0}% remaining" : $"{title}, usage unavailable";
            if (changed) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawGlyph(e.Graphics, glyph, 0, 7, Muted);
            TextRenderer.DrawText(e.Graphics, title, labelFont, new Rectangle(23, 0, Math.Max(0, Width - 86), 31), Ink,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Color tone = displayed switch
            {
                <= 15 => Color.FromArgb(255, 117, 139),
                <= 40 => Color.FromArgb(255, 192, 102),
                _ => Mint
            };
            if (remaining.HasValue)
                TextRenderer.DrawText(e.Graphics, $"{displayed:0}%", metricFont,
                    new Rectangle(0, 0, Width, 31), tone, TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            using var track = new SolidBrush(Color.FromArgb(58, 53, 78));
            using var fill = new SolidBrush(tone);
            int barWidth = Width;
            e.Graphics.FillRectangle(track, 0, 34, barWidth, 10);
            if (remaining.HasValue) e.Graphics.FillRectangle(fill, 0, 34, (float)(barWidth * displayed / 100), 10);
            const TextFormatFlags resetFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine
                | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (scheduled.Length == 0)
            {
                TextRenderer.DrawText(e.Graphics, countdown, Font, new Rectangle(0, 49, Width, 25), Muted, resetFlags);
                return;
            }

            int badgeWidth = Math.Min(Width, TextRenderer.MeasureText(countdown, labelFont).Width + 36);
            using var badge = new SolidBrush(Color.FromArgb(51, 45, 70));
            e.Graphics.FillRectangle(badge, 0, 49, badgeWidth, 25);
            DrawGlyph(e.Graphics, "clock", 5, 53, Muted);
            TextRenderer.DrawText(e.Graphics, countdown, labelFont, new Rectangle(25, 49, Math.Max(0, badgeWidth - 30), 25),
                Ink, resetFlags);
            int dateLeft = badgeWidth + 12;
            if (Width > dateLeft + 20)
            {
                int groupWidth = Math.Min(Width - dateLeft, TextRenderer.MeasureText(scheduled, Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 22);
                int start = Width - groupWidth;
                DrawGlyph(e.Graphics, "calendar", start, 53, Muted);
                TextRenderer.DrawText(e.Graphics, scheduled, Font, new Rectangle(start + 22, 49, groupWidth - 22, 25),
                    Muted, resetFlags);
            }
        }
    }
}

static class Desktop
{
    static Process[] Running()
    {
        var matches = new List<Process>();
        foreach (var app in Process.GetProcessesByName("ChatGPT"))
        {
            try
            {
                if (app.MainModule?.FileName.Contains(@"\WindowsApps\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) == true)
                { matches.Add(app); continue; }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            app.Dispose();
        }
        return matches.ToArray();
    }

    internal static bool IsRunning()
    {
        var apps = Running();
        try { return apps.Any(app => !app.HasExited); }
        finally { foreach (var app in apps) app.Dispose(); }
    }

    internal static bool IsIdle()
    {
        var apps = Running();
        try
        {
            if (apps.Length == 0) return true;
            DateTime started = apps.Min(app => app.StartTime.ToUniversalTime()).AddSeconds(-15);
            string home = Environment.GetEnvironmentVariable("CODEX_HOME")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            string sessions = Path.Combine(home, "sessions");
            if (!Directory.Exists(sessions)) return false;
            foreach (string path in Directory.EnumerateFiles(sessions, "rollout-*.jsonl", SearchOption.AllDirectories))
            {
                if (File.GetLastWriteTimeUtc(path) < started) continue;
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(file);
                bool hasLifecycle = false;
                var open = new HashSet<string>();
                while (reader.ReadLine() is { } line)
                {
                    if (!line.Contains("event_msg", StringComparison.Ordinal)) continue;
                    using var json = System.Text.Json.JsonDocument.Parse(line);
                    if (json.RootElement.Field("type").Text() != "event_msg") continue;
                    var payload = json.RootElement.Field("payload");
                    string id = payload.Field("turn_id").Text();
                    switch (payload.Field("type").Text())
                    {
                        case "task_started" or "turn_started":
                            hasLifecycle = true;
                            open.Add(id);
                            break;
                        case "task_complete" or "turn_complete" or "turn_aborted":
                            hasLifecycle = true;
                            if (id.Length == 0) open.Clear();
                            else open.Remove(id);
                            break;
                    }
                }
                if (!hasLifecycle || open.Count != 0) return false;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Text.Json.JsonException) { return false; }
        finally { foreach (var app in apps) app.Dispose(); }
    }

    internal static async Task<bool> CloseIdle()
    {
        var apps = Running();
        try
        {
            foreach (var app in apps)
                if (!app.HasExited && app.MainWindowHandle != IntPtr.Zero) app.CloseMainWindow();
            if (apps.Length > 0) await Task.Delay(TimeSpan.FromSeconds(2));
            if (!await Task.Run(IsIdle)) return false;

            // Limit termination to the installed Codex Desktop package, including its tray process.
            var remaining = Running();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                foreach (var app in remaining)
                {
                    try { if (!app.HasExited) app.Kill(); }
                    catch (InvalidOperationException) when (app.HasExited) { }
                }
                await Task.WhenAll(remaining.Select(app => app.WaitForExitAsync(timeout.Token)));
                return !IsRunning();
            }
            finally { foreach (var app in remaining) app.Dispose(); }
        }
        finally { foreach (var app in apps) app.Dispose(); }
    }

    internal static void Open() => Process.Start(new ProcessStartInfo("explorer.exe",
        @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App") { UseShellExecute = true });
}
