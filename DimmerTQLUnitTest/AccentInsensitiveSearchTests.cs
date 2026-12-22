using Dimmer.Data.Models;
using Dimmer.DimmerSearch.TQL;

namespace DimmerTQLUnitTest;

[TestClass]
public class AccentInsensitiveSearchTests
{
    private static readonly SongModel Accented = new()
    {
        Title = "Les Limites",
        OtherArtistsName = "Julien Dorée",
        AlbumName = "Ersatz",
        GenreName = "Variété"
    };

    private static readonly SongModel Plain = new()
    {
        Title = "Around the World",
        OtherArtistsName = "Daft Punk",
        AlbumName = "Homework",
        GenreName = "Electronic"
    };

    [TestMethod]
    [DataRow("artist:dor")]
    [DataRow("artist:doree")]
    [DataRow("artist:dorée")]
    [DataRow("artist:DOREE")]
    [DataRow("artist:DORÉE")]
    [DataRow("artist:=\"julien doree\"")]
    [DataRow("artist:^jülien")]
    [DataRow("artist:$doree")]
    [DataRow("genre:variete")]
    public void TextQuery_IgnoresAccentsAndCase(string query)
    {
        var plan = MetaParser.Parse(query);

        Assert.IsNull(plan.ErrorMessage);
        Assert.IsTrue(plan.InMemoryPredicate(Accented));
        Assert.IsFalse(plan.InMemoryPredicate(Plain));
        // RQL is accent-sensitive, so it must not filter these songs out beforehand.
        Assert.AreEqual("TRUEPREDICATE", plan.RqlFilter);
    }

    [TestMethod]
    public void AccentedQuery_MatchesUnaccentedValue()
    {
        Assert.IsTrue(MetaParser.Parse("artist:dàft").InMemoryPredicate(Plain));
    }

    [TestMethod]
    [DataRow("any:ete", true)]
    [DataRow("any:été", true)]
    [DataRow("any:ÉTÉ", true)]
    [DataRow("any:한국", true)]
    [DataRow("any:하구", false)] // Hangul syllables are not accented letters
    [DataRow("any:hiver", false)]
    public void LongText_IgnoresAccents(string query, bool expected)
    {
        var song = new SongModel { SearchableText = new string('x', 5000) + " l’e\u0301té 한국 " };

        Assert.AreEqual(expected, MetaParser.Parse(query).InMemoryPredicate(song));
    }

    [TestMethod]
    public void NegatedQuery_ExcludesAccentedValue()
    {
        var plan = MetaParser.Parse("not artist:doree");

        Assert.IsFalse(plan.InMemoryPredicate(Accented));
        Assert.IsTrue(plan.InMemoryPredicate(Plain));
    }

    [TestMethod]
    public void MixedQuery_KeepsNonTextClausesInRql()
    {
        Assert.AreEqual("ReleaseYear > 2000", MetaParser.Parse("artist:doree year:>2000").RqlFilter);
    }

    [TestMethod]
    public void Suggestions_IgnoreAccents()
    {
        var suggestions = AutocompleteEngine.GetSuggestions(["Édith", "Daft Punk"], [], [], "artist:edi", 10);

        CollectionAssert.AreEqual(new[] { "Édith" }, suggestions);
    }
}
