using System.Collections.Immutable;
using System.Text;
using Alife.Function.FunctionCaller;

[TestFixture]
public class XmlStreamParserTests
{
    [Test]
    public async Task TagEventsPreserveDocumentOrderAndStack()
    {
        XmlStreamParser parser = new();
        List<string> events = [];

        parser.TagOpened = () =>
        {
            events.Add($"open:{string.Join('/', parser.TagStack)}");
            return Task.CompletedTask;
        };
        parser.TagShotted = () =>
        {
            events.Add($"shot:{string.Join('/', parser.TagStack)}");
            return Task.CompletedTask;
        };
        parser.TagClosed = () =>
        {
            events.Add($"close:{string.Join('/', parser.TagStack)}");
            return Task.CompletedTask;
        };

        await parser.Feed("<root><child>text<item /></child></root>");

        Assert.That(events, Is.EqualTo(new[] {
            "open:root",
            "open:root/child",
            "shot:root/child/item",
            "close:root/child",
            "close:root",
        }));
    }

    [Test]
    public async Task ParametersPreserveKeyCaseAndMatchCaseInsensitively()
    {
        XmlStreamParser parser = new();
        ImmutableDictionary<string, string>? parameters = null;
        string[]? tagStack = null;

        parser.TagShotted = () =>
        {
            parameters = parser.TagParameters;
            tagStack = parser.TagStack.ToArray();
            return Task.CompletedTask;
        };

        await parser.Feed("<userProfile ID=\"1001\" role=\"admin\" />");

        Assert.That(tagStack, Is.EqualTo(new[] { "userProfile" }));
        Assert.That(parameters, Is.Not.Null);
        AssertParameters(parameters!, ("id", "1001"), ("role", "admin"));
        Assert.That(parameters!.Keys, Does.Contain("ID"));
        Assert.That(parameters!.Keys, Does.Not.Contain("id"));
        Assert.That(parameters.TryGetValue("ROLE", out string? role), Is.True);
        Assert.That(role, Is.EqualTo("admin"));
    }

    [Test]
    public async Task NestedTagInheritsAncestorAttributes()
    {
        XmlStreamParser parser = new();
        ImmutableDictionary<string, string>? parameters = null;

        parser.TagShotted = () =>
        {
            parameters = parser.TagParameters;
            return Task.CompletedTask;
        };

        await parser.Feed("<request id=\"1001\"><item type=\"text\" /></request>");

        Assert.That(parameters, Is.Not.Null);
        AssertParameters(parameters!, ("id", "1001"), ("type", "text"));
    }

    [Test]
    public async Task ContentDecodesEntitiesAndSkipsComments()
    {
        XmlStreamParser parser = new();
        StringBuilder content = new();

        parser.ContentGot = character =>
        {
            content.Append(character);
            return Task.CompletedTask;
        };

        await parser.Feed("<message>Hi &lt;A&gt; &amp; &quot;you&quot;<!-- hidden <tag> -->!</message>");

        Assert.That(content.ToString(), Is.EqualTo("Hi <A> & \"you\"!"));
    }

    [Test]
    public async Task PlainAreaDeliversRawContentWithoutDecodingEntities()
    {
        XmlStreamParser parser = new(["script"]);
        StringBuilder content = new();

        parser.ContentGot = character =>
        {
            content.Append(character);
            return Task.CompletedTask;
        };

        await parser.Feed("<script timeout=\"20\">if (a < b) print(\"&lt;\");</script>");

        Assert.That(content.ToString(), Is.EqualTo("if (a < b) print(\"&lt;\");"));
    }

    [Test]
    public async Task XmlFormContentIsAvailableWhenParentCloses()
    {
        XmlStreamParser parser = new(["oldString", "newString"]);
        ImmutableDictionary<string, string>? closingParameters = null;

        parser.ContentGot = _ => Task.CompletedTask;
        parser.TagClosed = () =>
        {
            if (parser.TagStack.Last() == "Edit")
                closingParameters = parser.TagParameters;
            return Task.CompletedTask;
        };

        await parser.Feed("<Edit filePath=\"a.txt\"><oldString>a < b</oldString><newString>c</newString></Edit>");

        Assert.That(closingParameters, Is.Not.Null);
        AssertParameters(
            closingParameters!,
            ("filePath", "a.txt"),
            ("oldString", "a < b"),
            ("newString", "c"));
    }

    [Test]
    public async Task FlushClosesOpenTagsAndClearsState()
    {
        XmlStreamParser parser = new();
        List<string> closedTags = [];

        parser.TagClosed = () =>
        {
            closedTags.Add(parser.TagStack.Last());
            return Task.CompletedTask;
        };

        await parser.Feed("<first a=\"1\"><second b=\"2\">tail");
        await parser.Flush();

        Assert.That(closedTags, Is.EqualTo(new[] { "second", "first" }));
        Assert.That(parser.TagStack, Is.Empty);
        Assert.That(parser.TagParameters, Is.Empty);
    }

    [Test]
    public async Task NestedAttributesAreRestoredAfterEachChild()
    {
        XmlStreamParser parser = new();
        List<ImmutableDictionary<string, string>> shots = [];
        ImmutableDictionary<string, string>? parent = null;
        parser.TagShotted = () =>
        {
            shots.Add(parser.TagParameters);
            return Task.CompletedTask;
        };
        parser.TagClosed = () =>
        {
            if (parser.TagStack.Last() == "parent")
                parent = parser.TagParameters;
            return Task.CompletedTask;
        };

        await parser.Feed("<parent id='outer'><first id='inner' #parallel='true' extra='x'/><second/><third id='third'/></parent><next/>");

        AssertParameters(shots[0], ("id", "inner"), ("#parallel", "true"), ("extra", "x"));
        AssertParameters(shots[1], ("id", "outer"));
        AssertParameters(shots[2], ("id", "third"));
        AssertParameters(parent!, ("id", "outer"));
        AssertParameters(shots[3]);
    }

    [Test]
    public async Task ClosingAndFlushingChildrenRestoresParentAttributes()
    {
        XmlStreamParser parser = new();
        List<ImmutableDictionary<string, string>> closed = [];
        parser.TagClosed = () =>
        {
            closed.Add(parser.TagParameters);
            return Task.CompletedTask;
        };

        await parser.Feed("<outer id='outer'><inner id='inner' extra='x'>");
        await parser.Flush();
        AssertParameters(closed[0], ("id", "inner"), ("extra", "x"));
        AssertParameters(closed[1], ("id", "outer"));
        Assert.That(parser.TagParameters, Is.Empty);

        closed.Clear();
        await parser.Feed("<outer id='outer'><inner id='inner' extra='x'></outer>");
        AssertParameters(closed[0], ("id", "inner"), ("extra", "x"));
        AssertParameters(closed[1], ("id", "outer"));
    }

    [Test]
    public async Task ClosedChildContentIsRetainedWithoutItsAttributes()
    {
        XmlStreamParser parser = new(["value"]);
        ImmutableDictionary<string, string>? parameters = null;
        parser.ContentGot = _ => Task.CompletedTask;
        parser.TagShotted = () =>
        {
            parameters = parser.TagParameters;
            return Task.CompletedTask;
        };

        await parser.Feed("<parent id='outer'><value id='inner' #background='true'>data</value><next/></parent>");
        AssertParameters(parameters!, ("id", "outer"), ("value", "data"));
    }

    static void AssertParameters(
        IReadOnlyDictionary<string, string> actual,
        params (string Key, string Value)[] expected)
    {
        Assert.That(actual, Has.Count.EqualTo(expected.Length));
        foreach ((string key, string value) in expected)
            Assert.That(actual[key], Is.EqualTo(value));
    }
}
