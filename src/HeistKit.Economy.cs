using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

internal sealed partial class HeistKit
{
    private TextBox cashInput, levelInput, xpInput;

    private void InitEconomyInputs()
    {
        cashInput = MakeEconomyInput("Cash amount", "99999");
        levelInput = MakeEconomyInput("Level", "25");
        xpInput = MakeEconomyInput("Experience", "1000");
        SizeChanged += (sender, args) => PositionEconomyInputs();
        PositionEconomyInputs();
    }

    private TextBox MakeEconomyInput(string name, string value)
    {
        var box = new TextBox {
            MaxLength = 14, BorderStyle = BorderStyle.FixedSingle, BackColor = Raised, ForeColor = Paper,
            Font = body, Visible = false, AccessibleName = name, Text = value, TextAlign = HorizontalAlignment.Center
        };
        Controls.Add(box);
        return box;
    }

    private void PositionEconomyInputs()
    {
        float x = ClientSize.Width / (float)DesignWidth, y = ClientSize.Height / (float)DesignHeight;
        cashInput.SetBounds((int)(658 * x), (int)(186 * y), (int)(136 * x), (int)(27 * y));
        levelInput.SetBounds((int)(658 * x), (int)(327 * y), (int)(136 * x), (int)(27 * y));
        xpInput.SetBounds((int)(658 * x), (int)(437 * y), (int)(136 * x), (int)(27 * y));
    }

    private void ShowEconomyInputs(bool show)
    {
        if (cashInput == null) return;
        cashInput.Visible = levelInput.Visible = xpInput.Visible = show;
    }

    private static bool ReadAmount(string text, int min, int max, out int amount)
    {
        var digits = new StringBuilder(text.Length);
        foreach (char character in text)
        {
            if (character == ',' || character == '\u066c' || char.IsWhiteSpace(character)) continue;
            int digit = CharUnicodeInfo.GetDecimalDigitValue(character);
            if (digit < 0) { amount = 0; return false; }
            digits.Append((char)('0' + digit));
        }
        return int.TryParse(digits.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out amount)
            && amount >= min && amount <= max;
    }

    private void SubmitEconomy(string action, TextBox input, int min, int max)
    {
        int amount;
        if (!ReadAmount(input.Text, min, max, out amount))
        {
            Feedback("Enter a whole number from " + min.ToString("N0") + " to " + max.ToString("N0") + ".");
            return;
        }
        SendEconomy(action, amount);
    }

    private void SendEconomy(string action, int amount)
    {
        if (!snapshot.EconomyReady || pending.Length > 0) return;
        if (preview)
        {
            switch (action)
            {
                case "cashadd": snapshot.Cash = Math.Min(999999999, snapshot.Cash + amount); break;
                case "cashset": snapshot.Cash = amount; break;
                case "levelset": snapshot.Level = amount; break;
                case "xpset": snapshot.Xp = amount; break;
                case "reset": snapshot = Snapshot.Demo(); break;
            }
            Feedback("Preview setting changed.");
            return;
        }

        string nonce = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        string line = string.Join("\t", snapshot.Session, nonce, action, amount.ToString(CultureInfo.InvariantCulture));
        if (TryWrite(Path.Combine(bridge, "economy.tsv"), line))
        {
            pending = nonce;
            Feedback("Waiting for the game to apply changes…");
        }
        else Feedback("Could not write to the game bridge.");
    }

    private void EconomyView(Graphics g)
    {
        string hint = snapshot.EconomyReady ? "Edit your wallet and progression in this private session." : SessionHint();
        PageTitle(g, "Economy", hint, 1);
        bool ready = snapshot.EconomyReady && pending.Length == 0;
        Box(g, new Rectangle(226, 126, 751, 133));
        Box(g, new Rectangle(226, 276, 751, 96));
        Box(g, new Rectangle(226, 386, 751, 96));
        TextAt(g, "Wallet", heading, Paper, 247, 145);
        TextAt(g, snapshot.Cash >= 0 ? "$" + snapshot.Cash.ToString("N0") : "—", numbers, Gold, 246, 180);
        TextAt(g, (snapshot.Options & 2) != 0 ? "Manual edit turns off Unlimited Cash." : "Choose an amount or use the quick add.", small, Muted, 247, 229);
        TextAt(g, "AMOUNT", label, Muted, 658, 165);
        Button(g, new Rectangle(807, 182, 65, 34), "Add", () => SubmitEconomy("cashadd", cashInput, 0, 999999999), true, ready && snapshot.Cash >= 0);
        Button(g, new Rectangle(881, 182, 75, 34), "Set cash", () => SubmitEconomy("cashset", cashInput, 0, 999999999), false, ready && snapshot.Cash >= 0);
        Button(g, new Rectangle(658, 221, 136, 28), "+99,999", () => SendEconomy("cashadd", 99999), false, ready && snapshot.Cash >= 0);

        TextAt(g, "Player level", heading, Paper, 247, 293);
        TextAt(g, snapshot.Level >= 0 ? snapshot.Level.ToString("N0") : "—", numbers, Gold, 246, 321);
        TextAt(g, "TARGET LEVEL", label, Muted, 658, 306);
        Button(g, new Rectangle(807, 322, 149, 35), "Set level", () => SubmitEconomy("levelset", levelInput, 1, 1000), true, ready && snapshot.Level >= 0);

        TextAt(g, "Current XP", heading, Paper, 247, 403);
        TextAt(g, snapshot.Xp >= 0 ? snapshot.Xp.ToString("N1") : "—", numbers, Gold, 246, 429);
        TextAt(g, "TARGET XP", label, Muted, 658, 416);
        Button(g, new Rectangle(807, 432, 149, 35), "Set XP", () => SubmitEconomy("xpset", xpInput, 0, 10000000), false, ready && snapshot.Xp >= 0);

        Button(g, new Rectangle(785, 505, 171, 33), "Restore original values", () => SendEconomy("reset", 0), false, ready);
        TextAt(g, snapshot.Mode == "menu_private" ? "Main menu  ·  private session" : "Wallet, level and XP", small, Muted, 247, 514);
    }
}
