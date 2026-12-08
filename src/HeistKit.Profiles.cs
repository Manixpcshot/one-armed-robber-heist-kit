using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class HeistKit
{
    private sealed class Profile
    {
        public string Name;
        public double Walk, Jump;
        public bool Protect;
        public int Options;
    }

    private readonly List<Profile> profiles = new List<Profile>();
    private readonly string profilesPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles.tsv");
    private TextBox profileInput;
    private Profile activeProfile;
    private int profilePage;
    private bool confirmRemove;

    private void LoadProfiles()
    {
        foreach (string line in ReadText(profilesPath).Split('\n'))
        {
            string[] parts = line.TrimEnd('\r').Split('\t');
            double walk, jump;
            int flags;
            if (parts.Length != 5 || parts[0].Length == 0 || parts[0].Length > 28 ||
                !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out walk) ||
                !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out jump) ||
                !(walk >= 1 && walk <= 3 && jump >= 1 && jump <= 3) ||
                !int.TryParse(parts[4], out flags) || flags < 0 || flags > 32767)
                continue;
            if (profiles.Count >= 30) break;
            profiles.Add(new Profile { Name = parts[0], Walk = walk, Jump = jump, Protect = parts[3] == "1", Options = flags });
        }
        profileInput = new TextBox { MaxLength = 28, BorderStyle = BorderStyle.FixedSingle,
            BackColor = Raised, ForeColor = Paper, Font = body, Visible = false, AccessibleName = "Profile name" };
        Controls.Add(profileInput);
        SizeChanged += (sender, args) => PositionProfileInput();
        PositionProfileInput();
    }

    private void PositionProfileInput()
    {
        if (profileInput == null) return;
        float x = ClientSize.Width / (float)DesignWidth, y = ClientSize.Height / (float)DesignHeight;
        profileInput.SetBounds((int)(248 * x), (int)(184 * y), (int)(205 * x), (int)(27 * y));
    }

    private bool PersistProfiles()
    {
        string contents = string.Join("\n", profiles.Select(profile =>
            string.Join("\t", profile.Name, profile.Walk.ToString(CultureInfo.InvariantCulture),
                profile.Jump.ToString(CultureInfo.InvariantCulture), profile.Protect ? "1" : "0",
                profile.Options.ToString(CultureInfo.InvariantCulture))));
        if (TryWrite(profilesPath, contents)) return true;
        Feedback("Could not save your profiles.");
        return false;
    }

    private void CaptureProfile(bool update)
    {
        string name = (update && activeProfile != null ? activeProfile.Name : profileInput.Text).Trim();
        if (name.Length == 0 || name.Any(char.IsControl))
        {
            Feedback("Enter a profile name.");
            return;
        }
        if (!update && (profiles.Count >= 30 || profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))))
        {
            Feedback("This name already exists or the profile list is full.");
            return;
        }
        var profile = new Profile { Name = name, Walk = snapshot.Walk, Jump = snapshot.Jump,
            Protect = snapshot.Protected, Options = snapshot.Options };
        var previous = activeProfile;
        int index = update ? profiles.IndexOf(previous) : profiles.Count;
        if (update) profiles[index] = profile;
        else profiles.Add(profile);
        if (!PersistProfiles())
        {
            if (update) profiles[index] = previous;
            else profiles.RemoveAt(index);
            return;
        }
        activeProfile = profile;
        profilePage = index / 5;
        profileInput.Clear();
        Feedback("Saved " + name + ".");
    }

    private void RemoveProfile()
    {
        if (!confirmRemove) { confirmRemove = true; return; }
        confirmRemove = false;
        int index = profiles.IndexOf(activeProfile);
        if (index < 0) return;
        var previous = activeProfile;
        profiles.RemoveAt(index);
        if (!PersistProfiles()) { profiles.Insert(index, previous); return; }
        activeProfile = null;
        Feedback("Profile removed.");
    }

    private void ProfilesView(Graphics g)
    {
        PageTitle(g, "Profiles", "Save the current kit and load it in another mission.", 3);
        Box(g, new Rectangle(226, 126, 353, 425));
        Box(g, new Rectangle(594, 126, 383, 425));
        TextAt(g, "Your profiles", heading, Paper, 247, 147);
        Button(g, new Rectangle(465, 179, 95, 34), "Save new", () => CaptureProfile(false), true, snapshot.PracticeReady);
        int pageCount = Math.Max(1, (profiles.Count + 4) / 5);
        profilePage = Math.Min(profilePage, pageCount - 1);
        for (int i = 0; i < 5 && profilePage * 5 + i < profiles.Count; i++)
        {
            var profile = profiles[profilePage * 5 + i];
            Button(g, new Rectangle(247, 227 + i * 41, 313, 34), profile.Name, () =>
            { activeProfile = profile; confirmRemove = false; }, activeProfile == profile);
        }
        Button(g, new Rectangle(247, 475, 76, 33), "Prev", () => profilePage--, false, profilePage > 0);
        Button(g, new Rectangle(484, 475, 76, 33), "Next", () => profilePage++, false, profilePage + 1 < pageCount);
        TextAt(g, (profilePage + 1) + " / " + pageCount, small, Muted, 385, 484);
        Button(g, new Rectangle(247, 512, 313, 28), "Range kit  ·  ammo, recoil and auto heal",
            () => Practice(1, 1, false, 1024 | 8192 | 16384), false, snapshot.PracticeReady && pending.Length == 0);

        string name = activeProfile == null ? "Choose a profile" : activeProfile.Name;
        TextAt(g, name, heading, Paper, 615, 147);
        bool ready = activeProfile != null && snapshot.PracticeReady && pending.Length == 0;
        Button(g, new Rectangle(615, 186, 168, 35), "Apply profile", () =>
            Practice(activeProfile.Walk, activeProfile.Jump, activeProfile.Protect, activeProfile.Options), true, ready);
        Button(g, new Rectangle(798, 186, 159, 35), "Update from game", () => CaptureProfile(true), false, ready);
        Button(g, new Rectangle(615, 230, 168, 35), confirmRemove ? "Confirm removal" : "Remove profile",
            RemoveProfile, false, activeProfile != null);
        Rule(g, 615, 292, 955, 292, Edge);
        TextAt(g, "Ready-made kits", heading, Paper, 615, 310);
        bool available = snapshot.PracticeReady && pending.Length == 0;
        Button(g, new Rectangle(615, 354, 342, 39), "Mobility  ·  2× speed and light gravity",
            () => Practice(2, 1.5, false, 8 | 64 | 512), false, available);
        Button(g, new Rectangle(615, 405, 342, 39), "Practice  ·  health guard and slow movement",
            () => Practice(1, 1, true, 4), false, available);
        Button(g, new Rectangle(615, 456, 342, 39), "Loot run  ·  5× valuables",
            () => Practice(1.5, 1, false, 16), false, available);
        Button(g, new Rectangle(615, 504, 342, 34), "Ghost  ·  hide, blind cameras and mute guard hearing",
            () => Practice(1, 1, false, 1 | 2048 | 4096), false, available);
    }

    private int sandboxPage;

    private void ModsView(Graphics g)
    {
        PageTitle(g, "Sandbox", snapshot.PracticeReady ? "Toggle modifiers for this mission." : SessionHint(), 0);
        Button(g, new Rectangle(226, 120, 144, 33), "Mission tools", () => sandboxPage = 0, sandboxPage == 0);
        Button(g, new Rectangle(380, 120, 144, 33), "Mobility", () => sandboxPage = 1, sandboxPage == 1);
        Button(g, new Rectangle(534, 120, 160, 33), "Stealth & Gear", () => sandboxPage = 2, sandboxPage == 2);
        Button(g, new Rectangle(809, 120, 168, 33), "Reset all", () => Practice(1, 1, false, 0), false,
            snapshot.PracticeReady && pending.Length == 0);
        if (sandboxPage == 2)
        {
            string rounds = snapshot.Rounds < 0 ? "Hold a weapon to start refilling." : "Refills the held magazine  ·  " + snapshot.Rounds + " rounds";
            ModRow(g, 168, 1024, "Unlimited ammo", rounds);
            ModRow(g, 244, 2048, "Blind cameras", "Disable the view sensors on security cameras.");
            ModRow(g, 320, 4096, "Quiet mode", "Turn off guard noise sensing in this mission.");
            ModRow(g, 396, 8192, "No recoil", "Suppress recoil strength on the held weapon.");
            ModRow(g, 472, 16384, "Auto heal", "Restore lost health while alive. Damage still applies.");
        }
        else if (sandboxPage == 1)
        {
            ModRow(g, 168, 32, "Fast crouch", "Triple your crouched movement speed.");
            ModRow(g, 244, 64, "Air steering", "Gain stronger directional control in the air.");
            ModRow(g, 320, 128, "Quick stop", "Brake harder when you release forward movement.");
            ModRow(g, 396, 256, "Turbo", "Run your character at 160% of normal time.");
            ModRow(g, 472, 512, "Triple jump", "Allow up to three jumps before landing.");
        }
        else
        {
            string cash = snapshot.Cash < 0 ? "Wallet unavailable" : snapshot.Cash.ToString("N0") + " in your wallet";
            ModRow(g, 168, 1, "Ghost mode", "Hide your model and turn off guard sight sensing.");
            ModRow(g, 244, 2, "Unlimited cash", cash + "  ·  restores on disable", snapshot.Cash >= 0);
            ModRow(g, 320, 4, "Slow movement", "Runs your character at 55% of normal time.");
            ModRow(g, 396, 8, "Low gravity", "Use 35% of the usual falling gravity.");
            ModRow(g, 472, 16, "5× loot value", "Multiply live valuables while this is enabled.");
        }
    }

    private void ModRow(Graphics g, int y, int flag, string title, string detail, bool available = true)
    {
        bool enabled = (snapshot.Options & flag) != 0;
        Box(g, new Rectangle(226, y, 751, 67));
        if (enabled) Panel(g, new Rectangle(229, y + 13, 3, 41), 1, Mint);
        TextAt(g, title, heading, Paper, 247, y + 9);
        TextAt(g, detail, small, Muted, 248, y + 42);
        Button(g, new Rectangle(793, y + 15, 163, 37), enabled ? "Turn off" : "Turn on",
            () => ToggleModifier(flag), enabled,
            snapshot.PracticeReady && pending.Length == 0 && (available || enabled));
    }

    private void ToggleModifier(int flag)
    {
        int next = snapshot.Options ^ flag;
        if ((next & flag) != 0 && flag == 256) next &= ~4;
        if ((next & flag) != 0 && flag == 4) next &= ~256;
        Practice(snapshot.Walk, snapshot.Jump, snapshot.Protected, next);
    }
}
