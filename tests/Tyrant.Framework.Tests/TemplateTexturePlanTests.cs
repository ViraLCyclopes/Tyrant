using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class TemplateTexturePlanTests
{
    [Fact]
    public void Every_coverage_combination_preserves_missing_or_failed_slots_and_minimizes_distinct_keys()
    {
        foreach (string[] keys in new[] { new[] { "a","b","c","d","e","f" }, new[] { "a","a","b","b","c","a" } })
        for (var bits = 0; bits < 64; bits++)
        {
            var slots = TemplateTexturePlan.Slots;
            var loaded = Enumerable.Range(0, 6).Where(i => (bits & (1 << i)) != 0).Select(i => slots[i]).ToHashSet();
            var plan = TemplateTexturePlan.Create(keys, loaded.Contains);
            var required = keys.Where((_, i) => !loaded.Contains(slots[i])).ToHashSet();
            var actual = keys.Select((key, i) => plan != null && plan.Redirect(i) ? keys[plan.Anchor] : key).ToArray();
            for (var i = 0; i < 6; i++)
                if (required.Contains(keys[i])) Assert.Equal(keys[i], actual[i]);
            Assert.Equal(Math.Max(1, required.Count), actual.Distinct().Count());
            Assert.Equal(actual.Distinct().Count(), plan?.After ?? keys.Distinct().Count());
            Assert.Equal(keys.Distinct().Count() == actual.Distinct().Count(), plan == null);
        }
    }

    [Fact]
    public void Invalid_or_already_shared_references_skip_preloading()
    {
        Assert.Null(TemplateTexturePlan.Create(["one"], _ => throw new Exception()));
        Assert.Null(TemplateTexturePlan.Create(["a","b","c","d","e",""], _ => throw new Exception()));
        Assert.Null(TemplateTexturePlan.Create(Enumerable.Repeat("one", 6).ToArray(), _ => throw new Exception()));
    }
}
