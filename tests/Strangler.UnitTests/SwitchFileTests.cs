using System.Text.Json;
using Gateway.Routing;

namespace Strangler.UnitTests;

public class SwitchFileTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "Strangler": { "Routes": { "invoices-read": { "Mode": "New", "NewPercent": 30, "NewCluster": "invoices" } } } }""")]
    [InlineData("""{ "Strangler": { "StickyHeader": "X-Tenant", "Routes": {} } }""")]
    public void A_file_of_objects_texts_and_numbers_is_fine(string json)
    {
        Assert.Null(Find(json));
    }

    [Theory]
    [InlineData("[]", "the file must be a JSON object.")]
    [InlineData("null", "the file must be a JSON object.")]
    [InlineData("\"New\"", "the file must be a JSON object.")]
    [InlineData("""{ "Strangler": null }""", "'Strangler' must be a text, a number or an object.")]
    [InlineData("""{ "Strangler": { "Routes": { "r": { "Mode": null } } } }""", "'Mode' must be a text, a number or an object.")]
    [InlineData("""{ "Strangler": { "Routes": { "r": { "Mode": ["New"] } } } }""", "'Mode' must be a text, a number or an object.")]
    [InlineData("""{ "Strangler": { "Routes": { "r": { "Mode": "Legacy", "Mode": "New" } } } }""", "'Mode' is written twice in 'r'.")]
    [InlineData("""{ "Strangler": { "Routes": { "r": { "Mode": "Legacy", "MODE": "New" } } } }""", "'MODE' is written twice in 'r'.")]
    [InlineData("""{ "Strangler": {}, "strangler": {} }""", "'strangler' is written twice in the file.")]
    public void Content_that_would_be_dropped_without_an_error_is_a_problem(string json, string expected)
    {
        Assert.Equal(expected, Find(json));
    }

    private static string? Find(string json)
    {
        using var document = JsonDocument.Parse(json);
        return SwitchFile.FindShapeProblem(document.RootElement, "the file", isScalarAllowed: false);
    }
}
