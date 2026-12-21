using System.Collections;
using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class AnimalIdsTests
{
    /// <summary>Shaped like the game's PersistentID.</summary>
    private struct GameId
    {
        public ulong uniqueID;
        public long idBasis;
    }

    [Fact]
    public void An_id_is_read_from_the_games_id_struct_and_from_a_plain_number()
    {
        Assert.Equal(7ul, AnimalIds.Of(new GameId { uniqueID = 7, idBasis = 1 }));
        Assert.Equal(7ul, AnimalIds.Of(7ul)); // the December 2026 game's maps
        Assert.Null(AnimalIds.Of("seven"));
        Assert.Null(AnimalIds.Of(null));
    }

    [Fact]
    public void Both_kinds_of_animal_map_give_their_ids()
    {
        var ids = new List<ulong>();

        Assert.True(AnimalIds.AddKeys(new Dictionary<GameId, string> { [new GameId { uniqueID = 1 }] = "a" }, ids));
        Assert.True(AnimalIds.AddKeys(new Dictionary<ulong, string> { [2] = "b", [3] = "c" }, ids));

        Assert.Equal([1ul, 2ul, 3ul], ids);
    }

    [Fact]
    public void A_map_whose_ids_cannot_be_read_is_not_an_empty_park()
    {
        var ids = new List<ulong>();

        Assert.False(AnimalIds.AddKeys(new Dictionary<string, string> { ["x"] = "a" }, ids)); // else every saved look would be dropped
        Assert.True(AnimalIds.AddKeys(new Dictionary<ulong, string>(), ids)); // a park without animals can be read
    }
}
