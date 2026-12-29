#nullable enable
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>A new deal for one of your own: what he's asking, what each length would take, and your offer.</summary>
    internal static class OfferPanel
    {
        public static void Open(LeagueView frame, PlayerPage page)
        {
            var p = page.Player;
            var panel = frame.OpenAsk($"A new deal for {p.Name}");
            var asked = frame.League.ExtensionTerms(p.Id);
            frame.Do(asked, () =>
            {
                if (panel.panel != null) Fill(frame, panel, p, asked.Result);
            });
        }

        private static void Fill(LeagueView frame, VisualElement panel, PlayerInfo p, DealTerms t)
        {
            panel.AddToClassList("wide");
            panel.Text($"He makes {Words.Money(p.Salary ?? 0)} now.", "ask-words");
            var body = panel.Box("ask-offer");
            var form = new OfferForm();
            form.For(p.Id, t, null);
            void Draw()
            {
                body.Clear();
                form.Under(body, new OfferTo
                {
                    Terms = t, Room = t.Room?.Dollars, Season = t.Room?.Season, Says = t.Room is { } room ? f => $"{Words.Season(room.Season)} cap room after: {Words.Money(room.Dollars - f.Salary)}." : (System.Func<OfferForm, string>?)null,
                    Close = () => frame.Shut(), Act = f =>
                    {
                        var said = frame.League.OfferExtension(p.Id, f.Salary, f.Years, f.TwoWay);
                        frame.Do(said, () =>
                        {
                            t.AttemptsLeft = said.Result.AttemptsLeft;
                            if (f.Answered(frame, said.Result)) frame.Shut();
                            else if (panel.panel != null) Draw();
                        });
                        return said;
                    },
                });
                frame.LandOn("make offer");
            }
            Draw();
        }
    }
}
