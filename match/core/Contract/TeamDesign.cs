// Mirrors the TeamDesign part of match/contract/match.schema.json. Lengths on cloth are centimetres.
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace HockeyGM.Match.Contract
{
    /// <summary>A team's logo and uniforms, as data. <see cref="Design.Kit"/> draws them.</summary>
    public sealed class TeamDesign
    {
        public int Version { get; set; } = 1;
        /// <summary>2 to 8 colours, as #rrggbb. Everything else can say "0" to "7" for one of these.</summary>
        public List<string> Palette { get; set; } = new List<string>();
        public List<DesignLayer> Logo { get; set; } = new List<DesignLayer>();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<DesignLayer>? Alt { get; set; }
        public Uniform Home { get; set; } = new Uniform();
        public Uniform Away { get; set; } = new Uniform();
        public Uniform Third { get; set; } = new Uniform();
    }

    public sealed class DesignFill
    {
        /// <summary>solid | linear | radial | none</summary>
        public string Kind { get; set; } = "solid";
        public string A { get; set; } = "0";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? B { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Angle { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? AOpacity { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? BOpacity { get; set; }

        public static DesignFill Solid(string colour) => new DesignFill { A = colour };
        public DesignFill Copy() => (DesignFill)MemberwiseClone();
    }

    public sealed class DesignLine
    {
        public string Color { get; set; } = "3";
        public double Width { get; set; }
    }

    /// <summary>One shape, mark or piece of text. A logo is 100 x 100, y down.</summary>
    public sealed class DesignLayer
    {
        public string Shape { get; set; } = "square";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Text { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Font { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Bend { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? R { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? FlipX { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? FlipY { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Mirror { get; set; }
        public DesignFill Fill { get; set; } = new DesignFill();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignLine? Line { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Opacity { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Group { get; set; }
        /// <summary>Jersey art only: front | back | sleeves</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? On { get; set; }
    }

    public sealed class DesignStripe
    {
        /// <summary>body | sleeves</summary>
        public string On { get; set; } = "body";
        /// <summary>Its middle, per cent of the way up from the hem or cuff.</summary>
        public double At { get; set; }
        public double Size { get; set; }
        public DesignFill Fill { get; set; } = new DesignFill();
    }

    public sealed class DesignPattern
    {
        public string Id { get; set; } = "";
        /// <summary>body | sleeves | all</summary>
        public string On { get; set; } = "all";
        public double Size { get; set; } = 1;
        public double Angle { get; set; }
        public DesignFill Fill { get; set; } = new DesignFill();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Opacity { get; set; }
    }

    public sealed class Uniform
    {
        public string Name { get; set; } = "";
        public JerseyDesign Jersey { get; set; } = new JerseyDesign();
        public SockDesign Socks { get; set; } = new SockDesign();
        public PantsDesign Pants { get; set; } = new PantsDesign();
        public GloveDesign Gloves { get; set; } = new GloveDesign();
        public string Helmet { get; set; } = "0";
        public string Skates { get; set; } = "3";
        public string Holders { get; set; } = "2";
        public StickDesign Stick { get; set; } = new StickDesign();
        public GoalieDesign Goalie { get; set; } = new GoalieDesign();
    }

    public sealed class JerseyDesign
    {
        public DesignFill Base { get; set; } = new DesignFill();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignFill? Sleeves { get; set; }
        public string Collar { get; set; } = "1";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public YokeDesign? Yoke { get; set; }
        public List<DesignStripe> Stripes { get; set; } = new List<DesignStripe>();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignPattern? Pattern { get; set; }
        public CrestDesign Crest { get; set; } = new CrestDesign();
        public PatchDesign Shoulders { get; set; } = new PatchDesign();
        public NumberDesign Number { get; set; } = new NumberDesign();
        public NameDesign Name { get; set; } = new NameDesign();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<DesignLayer>? Art { get; set; }
    }

    public sealed class YokeDesign
    {
        public string Style { get; set; } = "";
        public DesignFill Fill { get; set; } = new DesignFill();
    }

    public sealed class CrestDesign
    {
        /// <summary>logo | alt | name | none</summary>
        public string Art { get; set; } = "logo";
        public double Size { get; set; } = 29;
        public double Y { get; set; } = 36;
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignLine? Line { get; set; }
    }

    public sealed class PatchDesign
    {
        /// <summary>logo | alt | none</summary>
        public string Art { get; set; } = "none";
        public double Size { get; set; } = 9;
    }

    public sealed class NumberDesign
    {
        public string Font { get; set; } = "varsity";
        public DesignFill Fill { get; set; } = new DesignFill();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignLine? Line { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignLine? Line2 { get; set; }
        public double Size { get; set; } = 27;
        public bool Sleeves { get; set; } = true;
    }

    public sealed class NameDesign
    {
        public string Font { get; set; } = "oswald";
        public string Fill { get; set; } = "2";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignLine? Line { get; set; }
        public double Size { get; set; } = 6.5;
    }

    public sealed class SockDesign
    {
        public DesignFill Base { get; set; } = new DesignFill();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<DesignStripe>? Stripes { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignPattern? Pattern { get; set; }
    }

    public sealed class PantsDesign
    {
        public DesignFill Base { get; set; } = new DesignFill();
        /// <summary>A stripe down the outside of the leg.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignFill? Side { get; set; }
    }

    public sealed class GloveDesign
    {
        public string Base { get; set; } = "1";
        public string Cuff { get; set; } = "0";
        /// <summary>The padding across the fingers.</summary>
        public string Rolls { get; set; } = "1";
    }

    public sealed class StickDesign
    {
        public string Shaft { get; set; } = "3";
        public string Tape { get; set; } = "2";
    }

    public sealed class GoalieDesign
    {
        public string Style { get; set; } = "plain";
        public string Base { get; set; } = "2";
        public string One { get; set; } = "0";
        public string Two { get; set; } = "1";
        public string Cage { get; set; } = "#c4c9cf";
        public MaskDesign Mask { get; set; } = new MaskDesign();
    }

    public sealed class MaskDesign
    {
        public DesignFill Base { get; set; } = new DesignFill();
        /// <summary>Not painted here any more (a shape does it); the website's editor still has it.</summary>
        public string Chin { get; set; } = "1";
        /// <summary>logo | alt | none, on both sides</summary>
        public string Art { get; set; } = "logo";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DesignPattern? Pattern { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<DesignLayer>? Layers { get; set; }
    }
}
