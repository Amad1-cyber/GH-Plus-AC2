namespace MODAC2;

/// <summary>
/// The Accounts window (0.4.67, your "add to the MODAC2 GUI launcher, what accounts have been used in the past, dialog, pick which
/// one to use, with saved password or unsaved passwords + saved usernames"): the accounts this PC has played with, most recent
/// first, each with whether its password is saved here and when it was last used. Pick one to play with; add one (its password
/// remembered or not); forget a saved password; remove an account from the list. Opened from Settings (Accounts…) and by Play
/// when more than one account is known. Names live in <see cref="AccountBook"/>, passwords sealed in <see cref="HostSignIn"/>.
/// </summary>
internal sealed class AccountsDialog : Form
{
    /// <summary>The account chosen, when the window was closed with Play or Use.</summary>
    public string? Chosen { get; private set; }
    /// <summary>A password typed here for an account whose password is not remembered: for this Play only, never written down.</summary>
    public string? OneTimePassword { get; private set; }

    private readonly AccountBook.Book _book;
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, BorderStyle = BorderStyle.None };
    private readonly CheckBox _remember = new() { Text = "Remember this account's password on this PC (sealed for your Windows user)", AutoSize = true };
    private readonly CheckBox _askAtPlay = new() { Text = "Ask which account to use when I press Play", AutoSize = true };
    private readonly TextBox _newName = new() { PlaceholderText = "Account name", Width = 150, MaxLength = 32 };
    private readonly TextBox _newPassword = new() { PlaceholderText = "Password (optional)", Width = 150, MaxLength = 64, UseSystemPasswordChar = true };
    private readonly CheckBox _newRemember = new() { Text = "Remember it", Checked = true, AutoSize = true };
    private readonly Label _note = new() { Dock = DockStyle.Bottom, Height = 22, Padding = new(10, 3, 10, 0) };
    private string? _addedPassword, _addedName;
    private bool _filling;

    internal AccountsDialog(string current, bool forPlay)
    {
        _book = AccountBook.Load();
        if (AccountBook.IsName(current)) AccountBook.Of(_book, current);
        Text = forPlay ? "Play as which account?" : "Accounts";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; KeyPreview = true;
        StartPosition = FormStartPosition.CenterParent; ClientSize = new(560, 400);
        BackColor = Palette.Black; ForeColor = Palette.SilverBright; Font = new("Segoe UI", 9.5f);

        var heading = new Label { Dock = DockStyle.Top, Height = 40, Padding = new(10, 10, 10, 0), ForeColor = Palette.Gold,
            Text = forPlay ? "Choose the account to play with (double-click to play)." : "The accounts this PC has played with." };
        _list.BackColor = Palette.Field; _list.ForeColor = Palette.SilverBright;
        _list.Columns.Add("Account", 190); _list.Columns.Add("Password", 170); _list.Columns.Add("Last used", 160);
        var listPanel = new Panel { Dock = DockStyle.Fill, Padding = new(10, 0, 10, 6) };
        listPanel.Controls.Add(_list);

        // Adding an account: its name, its password (optional) and whether that password is remembered.
        var add = Flat("Add");
        add.Click += (_, _) => AddAccount();
        var adding = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38, Padding = new(8, 4, 8, 0), WrapContents = false };
        foreach (var box in new[] { _newName, _newPassword }) { box.BackColor = Palette.Field; box.ForeColor = Palette.SilverBright; }
        adding.Controls.AddRange([new Label { Text = "New:", AutoSize = true, Padding = new(0, 6, 0, 0), ForeColor = Palette.Silver }, _newName, _newPassword, _newRemember, add]);

        var options = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, Padding = new(8, 2, 8, 0), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        options.Controls.AddRange([_remember, _askAtPlay]);
        _askAtPlay.Checked = _book.AskAtPlay;

        var use = Flat(forPlay ? "Play" : "Use this account"); use.ForeColor = Palette.Gold;
        var forget = Flat("Forget password");
        var remove = Flat("Remove");
        var cancel = Flat("Cancel");
        use.Click += (_, _) => Accept();
        forget.Click += (_, _) => { if (Selected() is { } name) { HostSignIn.Forget(name); Say($"The saved password of {name} is forgotten on this PC."); Fill(name); } };
        remove.Click += (_, _) => Remove();
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new(8, 6, 8, 0), FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([cancel, use, remove, forget]);
        _note.ForeColor = Palette.Silver;

        Controls.Add(listPanel); Controls.Add(adding); Controls.Add(options); Controls.Add(buttons); Controls.Add(_note); Controls.Add(heading);
        AcceptButton = use; CancelButton = cancel;

        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.DoubleClick += (_, _) => Accept();
        _remember.CheckedChanged += (_, _) =>
        {
            if (_filling || Selected() is not { } name) return;
            AccountBook.Of(_book, name).RememberPassword = _remember.Checked;
            if (!_remember.Checked) HostSignIn.Forget(name); // not to be remembered: nothing kept
            SaveBook();
            Say(_remember.Checked ? $"{name}'s password will be remembered the next time it signs in." : $"{name}'s password is not kept on this PC: Play asks for it.");
            Fill(name);
        };
        _askAtPlay.CheckedChanged += (_, _) => { _book.AskAtPlay = _askAtPlay.Checked; SaveBook(); };
        Fill(AccountBook.IsName(current) ? current.Trim() : null);
        Shown += (_, _) => { Activate(); if (_list.Items.Count == 0) _newName.Focus(); else _list.Focus(); };
    }

    private static Button Flat(string text) => new() { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Palette.SilverBright, Margin = new(4, 0, 0, 0) };

    private void Fill(string? select)
    {
        _filling = true;
        _list.Items.Clear();
        foreach (var account in _book.Accounts.OrderByDescending(a => a.LastUsed ?? DateTimeOffset.MinValue))
        {
            var saved = HostSignIn.Has(account.Name);
            var password = saved ? "saved on this PC" : account.RememberPassword ? "not saved yet" : "not remembered";
            var item = new ListViewItem([account.Name, password, account.LastUsed is { } at ? at.ToString("yyyy-MM-dd HH:mm") : "not yet"]) { Tag = account.Name };
            _list.Items.Add(item);
            if (select is not null && account.Name.Equals(select, StringComparison.OrdinalIgnoreCase)) item.Selected = true;
        }
        if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0) _list.Items[0].Selected = true;
        _filling = false;
        ShowSelected();
    }

    private string? Selected() => _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as string : null;

    private void ShowSelected()
    {
        _filling = true;
        var name = Selected();
        _remember.Enabled = name is not null;
        _remember.Checked = name is null || AccountBook.Of(_book, name).RememberPassword;
        _filling = false;
    }

    private void AddAccount()
    {
        var name = _newName.Text.Trim();
        if (!AccountBook.IsName(name)) { Say("An account name is 1-32 letters, digits, dot, dash or underscore."); _newName.Focus(); return; }
        var password = _newPassword.Text;
        if (password.Length is > 0 and < 6) { Say("A password has 6 or more characters (or leave it empty: Play asks for it)."); _newPassword.Focus(); return; }
        var entry = AccountBook.Of(_book, name);
        entry.RememberPassword = _newRemember.Checked;
        if (password.Length > 0)
        {
            if (_newRemember.Checked)
                try { HostSignIn.Save(name, password); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                { Say("The password could not be saved on this PC: " + e.Message); }
            else { _addedName = name; _addedPassword = password; } // for this Play only
        }
        SaveBook();
        _newName.Clear(); _newPassword.Clear(); _newRemember.Checked = true;
        Say(password.Length == 0 ? $"{name} is added; Play asks for its password." :
            _newRemember.Checked ? $"{name} is added with its password saved." : $"{name} is added; its password is used for this Play only.");
        Fill(name);
    }

    private void Remove()
    {
        if (Selected() is not { } name) return;
        if (MessageBox.Show(this, $"Remove {name} from this PC's list? Its saved password is forgotten too; the account itself and its characters stay on the world.",
                "Accounts", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        _book.Accounts.RemoveAll(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        HostSignIn.Forget(name);
        SaveBook();
        Say($"{name} is removed from this PC's list.");
        Fill(null);
    }

    private void Accept()
    {
        if (Selected() is not { } name)
        {
            if (AccountBook.IsName(_newName.Text)) { AddAccount(); if (Selected() is null) return; name = Selected()!; }
            else { Say("Choose an account, or add one."); return; }
        }
        Chosen = name;
        OneTimePassword = _addedName is not null && _addedName.Equals(name, StringComparison.OrdinalIgnoreCase) ? _addedPassword : null;
        AccountBook.Of(_book, name).LastUsed = DateTimeOffset.Now;
        SaveBook();
        DialogResult = DialogResult.OK;
        Close();
    }

    private void SaveBook()
    {
        try { AccountBook.Save(_book); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("The list could not be saved: " + e.Message); }
    }

    private void Say(string text) => _note.Text = text;
}
