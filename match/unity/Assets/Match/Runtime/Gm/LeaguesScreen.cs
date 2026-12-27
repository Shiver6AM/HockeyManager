#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>The solo leagues kept on this computer: open one, start one, or bring one over from the website.</summary>
    public sealed class LeaguesScreen
    {
        private readonly VisualElement _panel;
        private readonly SaveFolder _saves;
        private readonly Action<LocalLeague> _open;
        private readonly Action _back;
        private readonly Label _note;
        private readonly VisualElement _list, _foot;
        private (Task Task, Action Then)? _doing;
        /// <summary>The league being renamed, or about to be deleted.</summary>
        private string _renaming = "", _deleting = "";
        private bool _making;

        /// <summary>It's doing something that can't be walked away from.</summary>
        public bool Busy => _doing != null;

        /// <param name="closing">The league last open, still being saved: it can't be opened again before that's done.</param>
        public LeaguesScreen(VisualElement panel, SaveFolder saves, Task closing, Action<LocalLeague> open, Action back)
        {
            (_panel, _saves, _open, _back) = (panel, saves, open, back);
            _list = panel.Add(new ScrollView(ScrollViewMode.Vertical), "list tall leagues");
            _note = panel.Text("", "league-note");
            _foot = panel.Box("foot");
            Wait("", closing, Fill);
        }

        /// <summary>Do something that takes a moment, and say what it is. Everything else waits.</summary>
        private void Wait(string what, Task task, Action then)
        {
            _note.text = what;
            _note.RemoveFromClassList("trouble");
            _panel.SetEnabled(false);
            _doing = (task, then);
        }

        public void Update()
        {
            Logos.Tick();
            if (_doing is not { } now || !now.Task.IsCompleted) return;
            _doing = null;
            _panel.SetEnabled(true);
            _note.text = "";
            if (now.Task.IsFaulted)
            {
                var why = now.Task.Exception!.GetBaseException();
                if (!(why is SaveException || why is InvalidOperationException || why is IOException)) Debug.LogException(why);
                Fill();
                _note.text = why.Message;
                _note.AddToClassList("trouble");
            }
            else now.Then();
        }

        /// <summary>Back out of a form first. True if there was one.</summary>
        public bool Escape()
        {
            if (Busy) return true;
            if (!_making && _renaming == "" && _deleting == "") return false;
            (_making, _renaming, _deleting) = (false, "", "");
            Fill();
            return true;
        }

        private void Open(string id) => Load("Opening the league…", _saves.Away(s => s.Open(id)));

        private void Load(string what, Task<LocalLeague> league) => Wait(what, league, () => _open(league.Result));

        private void Fill()
        {
            _foot.Clear();
            var list = ((ScrollView)_list).contentContainer;
            list.Clear();
            if (_making)
            {
                Make(list);
                return;
            }
            List<SaveSlot> slots;
            try
            {
                slots = _saves.List();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                (slots, _note.text) = (new List<SaveSlot>(), e.Message);
            }
            if (slots.Count == 0)
            {
                var none = list.Box("league-none");
                none.Text("Run a team for as many seasons as you like.", "hero-city");
                none.Text("32 teams, full rosters, a schedule and a salary cap. The AI runs everybody else. Your league is kept on this computer, and you can have as many as you want.", "dim wrap");
            }
            foreach (var s in slots) Card(list, s, s == slots[0]);
            _foot.Press("Back", _back);
            if (Pictures.CanChoose) _foot.Press("Bring one from the website", Import);
            _foot.Press("New league", () =>
            {
                _making = true;
                Fill();
            }, "button main" + (slots.Count == 0 ? " first" : ""));
            _panel.schedule.Execute(() => _panel.Q<Button>(className: "first")?.Focus());
        }

        private void Card(VisualElement list, SaveSlot s, bool first)
        {
            var card = list.Box("league-card");
            card.name = $"league {s.Id}";
            var a = s.About;
            if (a?.TeamId != null && a.Colors is { } colours) card.Logo(a.TeamId, colours, "crest-pick");
            else card.Box("crest crest-pick");
            var words = card.Box("league-words");
            if (_renaming == s.Id && a != null)
            {
                var field = words.Add(new TextField { value = a.Name, maxLength = 60 }, "league-field");
                if (!Device.Pad) field.schedule.Execute(field.Focus);
                void Rename()
                {
                    var name = field.value;
                    _renaming = "";
                    Wait("", Task.Run(() => _saves.Rename(s.Id, name)), Fill);
                }
                field.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter) Rename();
                }, TrickleDown.TrickleDown);
                LetterBoard.Beside(field, "League name");
                card.Press("Save name", Rename, "small-button main first");
                return;
            }
            words.Text(a?.Name ?? "A league that can't be read", "league-game");
            words.Text(s.Problem ?? $"{a!.Team ?? "No team yet"}  ·  {Words.Season(a.Season)}  ·  {a.Stage}  ·  {Words.Ago(a.Saved, DateTimeOffset.UtcNow)}", s.Problem == null ? "dim" : "tone-bad");
            if (_deleting == s.Id)
            {
                card.Text("Delete it for good?", "soft league-sure");
                card.Press("Delete", () =>
                {
                    _deleting = "";
                    Wait("Deleting…", Task.Run(() => _saves.Delete(s.Id)), Fill);
                }, "small-button main").name = $"delete {s.Id}";
                card.Press("Keep it", () => Escape(), "small-button keep first").name = $"keep {s.Id}";
                return;
            }
            if (s.Problem == null)
            {
                card.Press("Rename", () => Change(ref _renaming, s.Id), "small-button").name = $"rename {s.Id}";
                card.Press("Copy", () => Wait("Copying…", Task.Run(() => _saves.Copy(s.Id, Copied(a!.Name))), Fill), "small-button").name = $"copy {s.Id}";
            }
            card.Press("Delete", () => Change(ref _deleting, s.Id), "small-button").name = $"ask to delete {s.Id}";
            if (s.Problem == null) card.Press("Open", () => Open(s.Id), "small-button main" + (first ? " first" : "")).name = $"open {s.Id}";
        }

        private static string Copied(string name) => name.Length > 50 ? name.Substring(0, 50) + " (copy)" : name + " (copy)";

        private void Change(ref string what, string id)
        {
            (_renaming, _deleting) = ("", "");
            what = id;
            Fill();
        }

        private void Make(VisualElement list)
        {
            var row = list.Box("setting");
            row.Text("Name", "setting-label");
            var name = row.Add(new TextField { value = "Continental Hockey League", maxLength = 60 }, "league-field");
            LetterBoard.Beside(name, "League name");
            var start = 0;
            list.Pick("Begins", new[] { "Opening night", "The draft", "Before free agency" }, 0, i => start = i);
            var fantasy = false;
            list.Pick("Rosters", new[] { "Ready made", "Fantasy draft" }, 0, i => fantasy = i == 1);
            list.Text("In a fantasy draft every team picks its men from one pool first. You choose your team once you've seen them.", "dim wrap note");
            _foot.Press("Back", () => Escape());
            _foot.Press("Make the league", () =>
            {
                _making = false;
                var made = new NewLeague { Seed = unchecked((uint)Guid.NewGuid().GetHashCode()), Name = name.value, Start = start switch { 1 => "draft", 2 => "re-sign", _ => "season" }, Fantasy = fantasy };
                Load("Making 32 teams and signing their players…", _saves.Away(s => s.Create(made)));
            }, "button main first");
            _panel.schedule.Execute(() => _panel.Q<Button>(className: "first")?.Focus());
        }

        private void Import()
        {
            var file = Pictures.Choose("A league from the website (*.json, *.gz)\0*.json;*.gz\0\0", "Choose the file from Download league data");
            if (file == null) return;
            Load("Bringing the league over…", _saves.Away(s =>
            {
                var import = LeagueImport.Read(File.ReadAllBytes(file));
                // Whoever had the only team there has it here. With several managers, you choose.
                return s.Import(import, import.Managed.Count == 1 ? import.Managed[0].Id : null);
            }));
        }
    }
}
