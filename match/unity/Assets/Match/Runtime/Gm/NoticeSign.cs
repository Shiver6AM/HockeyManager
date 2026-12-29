#nullable enable
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>What a notice is about, drawn small beside it: a trade's two arrows, a draft's list, a signing's sheet, a calendar for the rest of the year, and the commissioner's star.</summary>
    internal sealed class NoticeSign : VisualElement
    {
        private readonly string _kind;

        public NoticeSign(string kind)
        {
            _kind = kind;
            pickingMode = PickingMode.Ignore;
            AddToClassList("notice-sign");
            generateVisualContent += Paint;
        }

        private void Paint(MeshGenerationContext ctx)
        {
            var (p, k) = (ctx.painter2D, Mathf.Min(contentRect.width, contentRect.height) / 24);
            if (k <= 0) return;
            p.strokeColor = resolvedStyle.color;
            p.fillColor = resolvedStyle.color;
            (p.lineWidth, p.lineCap, p.lineJoin) = (2 * k, LineCap.Round, LineJoin.Round);
            void Line(params float[] at)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(at[0], at[1]) * k);
                for (var i = 2; i < at.Length; i += 2) p.LineTo(new Vector2(at[i], at[i + 1]) * k);
                p.Stroke();
            }
            switch (_kind)
            {
                case "trade":
                    Line(4, 8, 20, 8);
                    Line(16, 4, 20, 8, 16, 12);
                    Line(20, 16, 4, 16);
                    Line(8, 12, 4, 16, 8, 20);
                    break;
                case "draft":
                    for (var y = 6; y <= 18; y += 6)
                    {
                        Line(9, y, 20, y);
                        Line(4, y, 4.5f, y);
                    }
                    break;
                case "free-agency":
                    Line(6, 3, 18, 3, 18, 21, 6, 21, 6, 3);
                    Line(9, 8, 15, 8);
                    Line(9, 17, 11, 14, 13, 17, 15, 15);
                    break;
                case "commissioner":
                    p.BeginPath();
                    for (var i = 0; i < 10; i++)
                    {
                        var (a, r) = (Mathf.PI * (i / 5f - 0.5f), i % 2 == 0 ? 10 : 4.4f);
                        var at = new Vector2(12 + r * Mathf.Cos(a), 12 + r * Mathf.Sin(a)) * k;
                        if (i == 0) p.MoveTo(at);
                        else p.LineTo(at);
                    }
                    p.ClosePath();
                    p.Fill();
                    break;
                default:
                    Line(4, 6, 20, 6, 20, 20, 4, 20, 4, 6);
                    Line(4, 11, 20, 11);
                    Line(8, 3, 8, 6);
                    Line(16, 3, 16, 6);
                    break;
            }
        }
    }
}
