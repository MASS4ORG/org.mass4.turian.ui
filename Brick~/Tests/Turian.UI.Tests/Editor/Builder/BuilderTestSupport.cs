namespace Turian.Tests;

/// <summary>Scratch directory and source helpers shared by the UI builder tests.</summary>
sealed class BuilderTempDirectory : IDisposable
{
    readonly string path = Path.Combine(Path.GetTempPath(), $"ui-builder-{Guid.NewGuid():N}");

    public BuilderTempDirectory() => Directory.CreateDirectory(path);

    public string FilePath(string name) => Path.Combine(path, name);

    public string Write(string name, string content)
    {
        var file = FilePath(name);
        File.WriteAllText(file, content);
        return file;
    }

    public void Dispose()
    {
        if (!Directory.Exists(path))
        {
            return;
        }
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
        }
        new DirectoryInfo(path).Attributes &= ~FileAttributes.ReadOnly;
        Directory.Delete(path, recursive: true);
    }
}

/// <summary>Short helpers to address elements and apply edits in tests.</summary>
static class BuilderTree
{
    public static UiNodeId Named(this UiSourceTree tree, string name)
        => tree.Elements.Single(e => e.Attribute("name")?.Value == name).Id;

    public static UiNodeId Tag(this UiSourceTree tree, string tag) => tree.Elements.Single(e => e.Name == tag).Id;

    /// <summary>A place among the children of a named element.</summary>
    public static UiOutlineSlot SlotIn(this UiSourceTree tree, string name, int index)
        => new(UiOutline.Of(tree).Find(tree.Named(name))!, index);

    public static string Result(this UiSourceTree tree, UiEdit? edit)
    {
        Assert.NotNull(edit);
        return tree.Apply(edit).Source;
    }
}

/// <summary>Varied well-formed and malformed sources for the round-trip tests.</summary>
static class BuilderCorpus
{
    public static readonly string[] Documents =
    [
        "",
        " \t\r\n",
        "<UI/>",
        "<UI />",
        "<UI></UI>",
        "<UI>\n  <Label text=\"A &amp; B\" />\n</UI>\n",
        "<UI>\r\n\t<Label\r\n\t\ttext='x'\r\n\t\tname=\"y\" />\r\n</UI>\r\n",
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- lead -->\n<UI xmlns=\"urn:a\" xmlns:x=\"urn:b\">\n  <x:Item x:id='1'/>\n</UI>",
        "<?xml version='1.0'?><?pi data?><!DOCTYPE UI [<!ENTITY e \"v\"><!-- c -->]><UI>&e;&#65;&#x42;&lt;</UI>",
        "<UI><![CDATA[ raw <not> markup & ]]><!-- c --> tail text <B>mixed</B> more</UI>",
        "<UI a=\"1\" b='2' c = \"3\" d\t=\n'4'><Child/><Child /><Child a=\"x\"/></UI>",
        "<UI>\n  <A>\n    <B>\n      <C/>\n    </B>\n  </A>\n</UI>",
        "<UI><A>text &amp; more</A><B/><C><D/></C></UI>",
        "﻿<UI><A/></UI>",
        "<UI>é中\U0001F600</UI>",
        "<UI><A></UI>",
        "<UI><A><B></A></UI>",
        "</UI>",
        "<UI></X></UI>",
        "<UI><!-- open",
        "<UI><![CDATA[ open",
        "<UI><?pi open",
        "<!DOCTYPE UI [ <!ENTITY a 'b'> ",
        "<UI a=\"1\" a=\"2\"/>",
        "<UI a=1 b=\"2\"/>",
        "<UI a>",
        "<UI a=\"unterminated\n<B/></UI>",
        "<UI a=\"1\"",
        "<UI",
        "<",
        "< >",
        "<UI><</UI>",
        "<UI>& bad &x; &#0; &#xZZ; &amp</UI>",
        "<UI>a<b a='<'/></UI>",
        "<UI/><UI/>",
        "text <UI/> text",
        "<UI / ><B = /></UI>",
        "<1bad><b$d/></1bad>",
        "<UI></UI",
        "<UI></ UI >",
        "<?xml version=\"1.0\"?><?xml again?><UI/>",
        "<UI>\r\r\n\n</UI>",
        "<UI a=\"\ud800\"/>",
    ];
}
