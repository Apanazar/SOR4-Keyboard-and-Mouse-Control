using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

internal static class Launcher
{
    private static readonly KeyValuePair<string, string>[] Bindings =
    {
        Binding("gameplayUp", "87"),
        Binding("gameplayLeft", "65"),
        Binding("gameplayDown", "83"),
        Binding("gameplayRight", "68"),
        Binding("attack", "74"),
        Binding("backAttack", "70"),
        Binding("pickupThrow", "81"),
        Binding("specialAttack", "69"),
        Binding("jump", "32"),
        Binding("ctrlOptionStarMoveWithPickupSpecial", "True"),
        Binding("ctrlOptionStarMoveButtonActive", "False")
    };

    [STAThread]
    private static int Main()
    {
        try
        {
            using (var running = new Mutex(false, @"Local\SOR4ControlsLauncher"))
            {
                bool acquired;
                try { acquired = running.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                    throw new InvalidOperationException("SOR4 Controls is already running.");

                try { RunGame(); }
                finally { running.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "SOR4 Controls",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static void RunGame()
    {
        string gameDirectory = AppDomain.CurrentDomain.BaseDirectory;
        string configPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Streets of Rage 4 Save and Config", "Config.txt");
        if (!File.Exists(Path.Combine(gameDirectory, "SOR4.exe")))
            throw new FileNotFoundException("Put SOR4Controls.exe next to SOR4.exe.");
        if (!File.Exists(configPath))
            throw new FileNotFoundException(
                "Config.txt is missing. Launch SOR4.exe once, then close the game and retry.");
        int sessionId;
        using (Process current = Process.GetCurrentProcess())
            sessionId = current.SessionId;
        foreach (Process game in Process.GetProcessesByName("SOR4"))
        {
            using (game)
                if (game.SessionId == sessionId)
                    throw new InvalidOperationException("Close Streets of Rage 4 before launching SOR4 Controls.");
        }

        string helperPath = Path.Combine(gameDirectory,
            "SOR4Mouse-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("SOR4Mouse.exe"))
            using (var helper = new FileStream(helperPath, FileMode.CreateNew, FileAccess.Write))
                payload.CopyTo(helper);

            ApplyControls(configPath);
            using (Process helper = Process.Start(new ProcessStartInfo(helperPath)
            {
                WorkingDirectory = gameDirectory,
                UseShellExecute = false
            }))
            {
                helper.WaitForExit();
                if (helper.ExitCode != 0)
                    throw new InvalidOperationException("The mouse launcher exited with code " + helper.ExitCode + ".");
            }
        }
        finally
        {
            DeleteTemporaryFile(helperPath);
        }
    }

    private static void ApplyControls(string configPath)
    {
        Encoding bytes = Encoding.GetEncoding(28591);
        string original = bytes.GetString(File.ReadAllBytes(configPath));
        if (!Regex.IsMatch(original, @"(?m)^(?:\xEF\xBB\xBF)?keyboardConfig\.gameplayUp[ \t]*:"))
            throw new InvalidDataException("Config.txt does not contain the expected SOR4 keyboard settings.");

        string updated = original;
        string newline = original.Contains("\r\n") ? "\r\n" : "\n";
        foreach (KeyValuePair<string, string> binding in Bindings)
        {
            var line = new Regex(@"(?m)^((?:\xEF\xBB\xBF)?" + Regex.Escape(binding.Key)
                + @"[ \t]*:[ \t]*)[^\r\n]*");
            if (line.IsMatch(updated))
                updated = line.Replace(updated, match => match.Groups[1].Value + binding.Value);
            else
                updated += (updated.EndsWith("\n") ? "" : newline)
                    + binding.Key + ": " + binding.Value + newline;
        }

        if (updated == original)
            return;

        string suffix = DateTime.Now.ToString("yyyyMMdd-HHmmss")
            + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string temporary = configPath + ".tmp-" + suffix;
        try
        {
            File.WriteAllBytes(temporary, bytes.GetBytes(updated));
            File.Replace(temporary, configPath, configPath + ".bak-" + suffix);
        }
        finally
        {
            DeleteTemporaryFile(temporary);
        }
    }

    private static KeyValuePair<string, string> Binding(string action, string key)
    {
        return new KeyValuePair<string, string>("keyboardConfig." + action, key);
    }

    private static void DeleteTemporaryFile(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
