namespace Turian.Tests;

/// <summary>A control writes the player's choice to its binding unless the document says otherwise.</summary>
public sealed class UiWriteBackTests
{
    sealed class Model
    {
        public bool Done { get; set; }
        public bool Locked { get; } = false;
        public float Ratio { get; set; } = 0.5f;
        public Vector2 Point { get; set; }
        public string Name { get; set; } = "Ann";
        public string Choice { get; set; } = "Spanish";
        public List<Model> Rows { get; } = [];
    }

    static (UiFrameHarness Ui, Model Model) Show(string body)
    {
        var model = new Model();
        var ui = new UiFrameHarness($"<UI>{body}</UI>");
        ui.Renderer.Bind(model);
        ui.Frames(UiInputKit.Idle);
        return (ui, model);
    }

    /// <summary>No mode writes back; OneWay and OneTime keep the model as it is, silently.</summary>
    [Theory]
    [InlineData("{Done}", true)]
    [InlineData("{Done, mode=TwoWay}", true)]
    [InlineData("{Done, mode=OneWay}", false)]
    [InlineData("{Done, mode=OneTime}", false)]
    public void AChoiceIsWrittenUnlessTheModeForbidsIt(string binding, bool written)
    {
        var (ui, model) = Show($"""<Checkbox checked="{binding}" width="100" height="20" />""");

        UiInputKit.Click(ui, 8, 8);

        Assert.Equal(written, model.Done);
        Assert.Empty(ui.Renderer.Diagnostics);
    }

    /// <summary>An entry of a <c>Bindings</c> block without a mode writes back too.</summary>
    [Fact]
    public void ABindingsEntryWithoutAModeWritesBack()
    {
        var (ui, model) = Show("""
            <Checkbox name="done" width="100" height="20" />
            <Bindings><Binding element="done" property="checked" path="Done" /></Bindings>
            """);

        UiInputKit.Click(ui, 8, 8);

        Assert.True(model.Done);
    }

    /// <summary>A target that cannot be written is reported once, however often the player tries.</summary>
    [Theory]
    [InlineData("{Locked}")]
    [InlineData("{Missing}")]
    [InlineData("{Missing.Deeper}")]
    [InlineData("{Done | percent}")]
    public void AnUnwritableTargetIsReportedOnce(string binding)
    {
        var (ui, _) = Show($"""<Checkbox checked="{binding}" width="100" height="20" />""");

        UiInputKit.Click(ui, 8, 8);
        UiInputKit.Click(ui, 8, 8);

        Assert.Single(ui.Renderer.Diagnostics, static message => message.Contains("written back", StringComparison.Ordinal));
    }

    /// <summary>A member of a struct is a copy and a value that does not fit is refused, neither throwing.</summary>
    [Fact]
    public void MemberPathRefusesWhatItCannotKeep()
    {
        var model = new Model();

        Assert.False(MemberPath.TryWrite(model, "Point.X", 1f));
        Assert.False(MemberPath.TryWrite(model, "Ratio", "half"));
        Assert.True(MemberPath.TryWrite(model, "Ratio", "0.25"));
    }

    /// <summary>A row of a repeat writes to its own item.</summary>
    [Fact]
    public void ARepeatedRowWritesItsItem()
    {
        var model = new Model();
        model.Rows.Add(new Model());
        var ui = new UiFrameHarness("""
            <UI><Repeat items="{Rows}" as="row"><Checkbox checked="{row.Done}" width="100" height="20" /></Repeat></UI>
            """);
        ui.Renderer.Bind(model);
        ui.Frames(UiInputKit.Idle);

        UiInputKit.Click(ui, 8, 8);

        Assert.True(model.Rows[0].Done);
    }

    /// <summary>A model that changes under a focused field is not overwritten with the field's old text.</summary>
    [Fact]
    public void AFocusedFieldWritesOnlyWhatThePlayerTypes()
    {
        var (ui, model) = Show("""<TextField value="{Name}" width="100" height="24" />""");
        UiInputKit.Click(ui, 10, 10);

        model.Name = "Bob";
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        Assert.Equal("Bob", model.Name);
    }

    /// <summary>A translated option still writes its authored text as the value.</summary>
    [Fact]
    public void ATranslatedChoiceWritesTheAuthoredValue()
    {
        var model = new Model();
        var ui = new UiFrameHarness("""
            <UI><RadioGroup value="{Choice}" width="150" height="60">
              <Radio text="English" /><Radio text="Spanish" />
            </RadioGroup></UI>
            """);
        ui.Renderer.Bind(model);
        ui.Renderer.TextResolver = static (_, source) => $"fr:{source}";
        ui.Frames(UiInputKit.Idle);

        UiInputKit.Click(ui, 8, 8);

        Assert.Equal("English", model.Choice);
    }
}
