using Tyrant.Cli;
using Tyrant.Core.Tests;

namespace Tyrant.Cli.Tests;

public class GameCliTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var (oldOut, oldErr) = (Console.Out, Console.Error);
        var (o, e) = (new StringWriter(), new StringWriter());
        Console.SetOut(o);
        Console.SetError(e);
        try { return (CliApp.Run(args), o.ToString(), e.ToString()); }
        finally { Console.SetOut(oldOut); Console.SetError(oldErr); }
    }

    private static string Workspace(FakeGame game)
    {
        var dir = Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"), "ws");
        Assert.Equal(ExitCodes.Ok, Run("workspace", "init", dir, "--game", game.Root).Code);
        return dir;
    }

    [Fact]
    public void Game_status_names_both_framework_versions()
    {
        using var game = new FakeGame();

        var (code, output, _) = Run("game", "status", "-w", Workspace(game));

        Assert.Equal(ExitCodes.Ok, code);
        Assert.Contains("not installed", output);
        Assert.Contains(Tyrant.Framework.Core.FrameworkInfo.Version, output);
    }

    [Fact]
    public void Game_performance_report_switches_it_and_says_where_it_is_written()
    {
        using var game = new FakeGame();
        var ws = Workspace(game);
        Directory.CreateDirectory(Path.Combine(game.Root, "Mods"));
        Directory.CreateDirectory(Path.Combine(game.Root, "UserData", "Tyrant"));
        File.WriteAllText(Path.Combine(game.Root, "Mods", "Tyrant.Framework.dll"), "framework");
        File.WriteAllText(Path.Combine(game.Root, "UserData", "Tyrant", "install.json"), """{"installedLoader":true,"files":[],"createdDirs":[]}""");

        var on = Run("game", "performance-report", "on", "-w", ws);
        Assert.Equal(ExitCodes.Ok, on.Code);
        Assert.Contains("Latest.log", on.Out);
        Assert.Contains("Performance report: on", Run("game", "status", "-w", ws).Out);

        Assert.Equal(ExitCodes.Ok, Run("game", "performance-report", "off", "-w", ws).Code);
        Assert.Contains("Performance report: off", Run("game", "status", "-w", ws).Out);
        Assert.NotEqual(ExitCodes.Ok, Run("game", "performance-report", "maybe", "-w", ws).Code);
    }

    [Fact]
    public void The_game_branch_offers_install_update_and_uninstall()
    {
        var (code, output, _) = Run("game", "--help");

        Assert.Equal(ExitCodes.Ok, code);
        Assert.Contains("install", output);
        Assert.Contains("update", output);
        Assert.Contains("uninstall", output);
    }
}
