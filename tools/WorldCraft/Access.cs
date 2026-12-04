using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MODAC2.WorldCraftApp;

/// <summary>
/// Who may edit a world (World Craft 1): Kingsland asks for its admin password (only the MOD-AC2S host build knows it, as a salted hash);
/// any other world asks for its own registered admin account and password, registering them at its first opening.
/// </summary>
internal static class Access
{
    public static bool Unlock(CraftWorld world, Window? owner)
    {
        var admin = new WorldAdmin(world.CraftFile);
        var register = !world.IsKingsland && !admin.Registered;
        var window = new Window { Title = $"World Craft · {world.Title}", Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, Owner = owner };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(Theme.Heading(world.IsKingsland ? "Kingsland admin password" : register ? $"Register {world.Title}'s admin" : $"Sign in to edit {world.Title}"));
        panel.Children.Add(Theme.Note(world.IsKingsland ? "Kingsland is the live world: only its admins edit it." :
            register ? "This world has no editor account yet. Choose the admin account and password that will open it in World Craft from now on " +
                       "(kept on this PC beside the world, the password only as a salted hash)."
                     : $"Enter this world's admin account and password (registered as {admin.Account})."));
        var account = new TextBox { Margin = new Thickness(4), Visibility = world.IsKingsland ? Visibility.Collapsed : Visibility.Visible };
        if (!world.IsKingsland) { panel.Children.Add(Theme.Note("Account")); panel.Children.Add(account); }
        panel.Children.Add(Theme.Note("Password"));
        var password = new PasswordBox { MaxLength = 64, Margin = new Thickness(4) }; panel.Children.Add(password);
        var again = new PasswordBox { MaxLength = 64, Margin = new Thickness(4) };
        if (register) { panel.Children.Add(Theme.Note("Password again")); panel.Children.Add(again); }
        var problem = new TextBlock { Foreground = Theme.Ember, Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }; panel.Children.Add(problem);
        var ok = new Button { Content = register ? "Register and open" : "Open", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 120 };
        var tries = 0;
        ok.Click += (_, _) =>
        {
            if (register)
            {
                if (WorldAdmin.Check(account.Text, password.Password, again.Password) is { } why) { problem.Text = why; return; }
                try { admin.Register(account.Text, password.Password); window.DialogResult = true; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { problem.Text = e.Message; }
                return;
            }
            var right = world.IsKingsland ? EditorSequence.VerifyPin(password.Password) : admin.Verify(account.Text, password.Password);
            if (right) { window.DialogResult = true; return; }
            password.Clear(); problem.Text = ++tries >= 3 ? "Wrong three times." : world.IsKingsland ? "Wrong password." : "Wrong account or password.";
            if (tries >= 3) window.DialogResult = false;
        };
        panel.Children.Add(ok); window.Content = panel;
        window.Loaded += (_, _) => Keyboard.Focus(world.IsKingsland ? password : account);
        return window.ShowDialog() == true;
    }
}
