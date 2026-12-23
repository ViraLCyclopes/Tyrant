using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class RigCostsTests
{
    [Fact]
    public void All_edited_animals_and_bones_are_counted_and_the_time_is_split_by_step()
    {
        var costs = new RigCosts { AnimationMs = 2.1, GrowthMs = 1.5, FinalMs = 0.8 };
        costs.Add("concav", "tyrant.concav.concav", bones: 43, moved: 42, unlisted: 30);
        costs.Add("concav", "tyrant.concav.concav", bones: 43, moved: 42, unlisted: 30);
        costs.Add("rex", "Tyrannosaurus", bones: 5, moved: 4, unlisted: 0);

        Assert.Equal("  Rig edits: 3 animals with 91 edited bones (88 only moved, 60 not on the game's bone list); 2.10 ms after the animation, 1.50 ms after growth, 0.80 ms at the end of the frame.",
            costs.Lines()[0]);
    }

    [Fact]
    public void Each_mods_edit_has_its_share_of_the_time_by_bones_with_the_costliest_first()
    {
        // 91 bones in the first and last step; only the 31 in the game's bone tree in the second.
        var costs = new RigCosts { AnimationMs = 0.80, GrowthMs = 0.31, FinalMs = 0.11 };
        costs.Add("rex", "Tyrannosaurus", 5, 4, 0);
        costs.Add("concav", "tyrant.concav.concav", 43, 42, 30);
        costs.Add("concav", "tyrant.concav.concav", 43, 42, 30);

        Assert.Equal(
        [
            "    1.12 ms: concav on tyrant.concav.concav, 2 animals with 43 edited bones each (42 only moved, 30 not on the game's bone list)", // 0.86 + 0.26
            "    0.10 ms: rex on Tyrannosaurus, 1 animal with 5 edited bones (4 only moved, 0 not on the game's bone list)", // 0.05 + 0.05
        ], costs.Lines().Skip(1));
    }

    [Fact]
    public void The_mods_shares_add_up_to_the_whole_time()
    {
        var costs = new RigCosts { AnimationMs = 1, GrowthMs = 2, FinalMs = 3 };
        costs.Add("a", "A", 10, 0, 10);
        costs.Add("b", "B", 10, 0, 0);

        Assert.Equal(["    4.00 ms: b on B, 1 animal with 10 edited bones (0 only moved, 0 not on the game's bone list)",
            "    2.00 ms: a on A, 1 animal with 10 edited bones (0 only moved, 10 not on the game's bone list)"], costs.Lines().Skip(1));
    }

    [Fact]
    public void When_no_bone_is_in_the_games_tree_the_shares_are_still_numbers()
    {
        var costs = new RigCosts { AnimationMs = 1, GrowthMs = 0.5, FinalMs = 1 };
        costs.Add("a", "A", 10, 0, 10);

        Assert.StartsWith("    2.50 ms: a on A", costs.Lines()[1]);
    }

    [Fact]
    public void Two_skins_of_one_mod_with_different_edits_are_told_apart()
    {
        var costs = new RigCosts();
        costs.Add("concav", "Concavenator", 43, 42, 30);
        costs.Add("concav", "Concavenator", 7, 0, 5);

        Assert.Equal(3, costs.Lines().Count);
    }

    [Fact]
    public void An_animal_whose_bones_were_not_searched_yet_does_not_make_a_second_line()
    {
        // A just placed animal: which of its bones are missing is known a frame later.
        var costs = new RigCosts();
        costs.Add("concav", "Concavenator", 43, 42, 0);
        costs.Add("concav", "Concavenator", 43, 42, 30);

        var line = Assert.Single(costs.Lines().Skip(1));
        Assert.Contains("30 not on the game's bone list", line);
    }

    [Fact]
    public void Only_the_costliest_are_named_and_the_rest_is_summed()
    {
        var costs = new RigCosts { AnimationMs = 66 }; // 1 ms for each bone: 1 + 2 + … + 11
        for (var i = 1; i <= RigCosts.Shown + 3; i++) costs.Add("mod" + i, "Species" + i, i, 0, 0);

        var lines = costs.Lines();

        Assert.Equal(1 + RigCosts.Shown + 1, lines.Count);
        Assert.Contains($"mod{RigCosts.Shown + 3} on", lines[1]);
        Assert.Equal("    6.00 ms: 3 more", lines[^1]); // 1 + 2 + 3
    }

    [Fact]
    public void Without_edited_animals_there_is_nothing_to_say()
    {
        Assert.Empty(new RigCosts().Lines());
    }

    [Fact]
    public void Numbers_look_the_same_in_every_language()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            var costs = new RigCosts { AnimationMs = 2.1 };
            costs.Add("rex", "Tyrannosaurus", 5, 4, 0);
            Assert.Contains("2.10 ms", costs.Lines()[0]);
            Assert.Contains("2.10 ms", costs.Lines()[1]);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void The_performance_report_ends_with_the_rig_edits()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, new double[CostMeter.Parts]);
        var costs = new RigCosts();
        costs.Add("rex", "Tyrannosaurus", 5, 4, 0);

        var with = report.Lines(new PerformanceNumbers { Rigs = costs });
        var without = report.Lines(new PerformanceNumbers());

        Assert.Equal(5, without.Count);
        Assert.Equal(without.Concat(costs.Lines()), with);
        Assert.Equal(7, with.Count);
    }
}
