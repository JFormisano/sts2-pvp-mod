using System.Text.RegularExpressions;

namespace Sts2Pvp.Verify.Tests;

public class RunTests
{
    static Step Went(StepKind kind, bool ok, bool counts) => new(DateTime.Now, "host", "check text a|b", kind, ok, counts, "found");
    static Run With(params Step[] steps) => new() { Commit = "abc", Build = "0.4.0-abc.1", Steps = steps.ToList() };

    [Fact] public void A_report_passes_only_with_checks_that_all_passed()
    {
        Assert.StartsWith("# PASS: all 1", Report.Text(With(Went(StepKind.Check, true, true))));
        Assert.StartsWith("# FAIL: 1 of 2", Report.Text(With(Went(StepKind.Check, true, true), Went(StepKind.Check, false, true))));
        Assert.StartsWith("# FAIL", Report.Text(With(Went(StepKind.Check, true, true), Went(StepKind.Action, false, true)))); // a step in a file, or saves changed
        var nothing = With(Went(StepKind.Action, true, false));
        Assert.StartsWith("# NOTHING CHECKED", Report.Text(nothing));
        Assert.False(Report.Passed(nothing));
    }

    [Fact] public void A_report_names_the_code_and_the_shortcuts_and_misses()
    {
        var text = Report.Text(With(Went(StepKind.Check, true, true), Went(StepKind.Shortcut, true, false), Went(StepKind.Action, false, false)));
        Assert.Contains("Commit: abc", text);
        Assert.Contains("## Shortcuts", text);
        Assert.Contains("## Steps that did not go through", text);
        Assert.Contains("a\\|b", text); // a | would break the table
    }

    [Fact] public void A_report_lists_the_switches_a_copy_was_started_with()
    {
        var run = With(Went(StepKind.Check, true, true));
        run.Switches.Add("host: started with STS2PVP_AUTOMATCH=win");
        Assert.Contains("## Shortcuts taken to get there\n\n- host: started with STS2PVP_AUTOMATCH=win", Report.Text(run).ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("[ERROR] [Sts2Pvp] [duel] resolving a duel turn failed: x", true)]
    [InlineData("ERROR: System.NullReferenceException: x", true)]
    [InlineData("USER ERROR: x", true)]
    [InlineData("System.InvalidOperationException: x", true)]
    [InlineData("[INFO] [Sts2Pvp] [match] no error here", false)]
    [InlineData("WARNING: x", false)]
    public void Errors_in_the_games_log_are_found(string line, bool error) => Assert.Equal(error, Sight.IsError(line));

    [Fact] public void Words_keep_quoted_text_together_and_drop_comments()
    {
        Assert.Equal(new[] { "guest", "check", "text", "End Turn", "" }, Words.Split("guest check text \"End Turn\" \"\"   # note"));
        Assert.Equal(new[] { "click", "Strike#2" }, Words.Split("click Strike#2"));
        Assert.Empty(Words.Split("  # only a comment"));
        Assert.Throws<VerifyException>(() => Words.Split("click \"Host"));
    }

    [Fact] public void Unknown_flags_are_refused() => Assert.Throws<VerifyException>(() => new Flags(new[] { "--coppies", "2" }, "--copies"));

    static readonly string[] Known =
    { "click", "rightclick", "hover", "drag", "scroll", "type", "key", "pad", "check", "wait", "shot", "film", "cut", "skip", "give", "close", "kill", "go", "run", "pause", "look", "state" };

    [Fact] public void Every_steps_file_uses_real_commands_and_routes()
    {
        var folder = Path.Combine(Repo.Root(), "tools", "Verify");
        foreach (var file in Directory.GetFiles(folder, "*.steps", SearchOption.AllDirectories))
            foreach (var words in File.ReadAllLines(file).Select(Words.Split).Where(w => w.Count > 0))
            {
                if (words[0] is "host" or "guest") words.RemoveAt(0);
                Assert.True(Known.Contains(words[0]), $"{file}: {words[0]}");
                if (words[0] == "go") Assert.True(File.Exists(Path.Combine(folder, "routes", words[1] + ".steps")), $"{file}: go {words[1]}");
            }
    }

    [Fact] public void Every_feature_in_the_map_says_what_it_is_how_to_reach_it_and_a_real_route()
    {
        var root = Repo.Root();
        var features = File.ReadAllText(Path.Combine(root, "docs", "features.md")).Split("\n### ").Skip(1).ToList();
        Assert.NotEmpty(features);
        foreach (var f in features)
        {
            foreach (var part in new[] { "What: ", "Reach: ", "Route: " }) Assert.True(f.Contains("\n" + part), $"'{f.Split('\n')[0].Trim()}' has no {part}");
            var route = Regex.Match(f, @"^Route: `([a-z-]+)`", RegexOptions.Multiline);
            if (route.Success) Assert.True(File.Exists(Path.Combine(root, "tools", "Verify", "routes", route.Groups[1].Value + ".steps")), route.Value);
        }
    }
}
