using System.Collections.Generic;
using CoachXuphir.Core;

namespace CoachXuphir.Tests
{
    /// <summary>Presenter palsu: mencatat panggilan dan bisa disetel "sibuk".</summary>
    public sealed class TestPresenter : ITurnPresenter
    {
        public readonly List<string> Calls = new List<string>();
        public bool Busy;
        public TurnTimeline LastTimeline;

        public bool IsBusy => Busy;

        public void BeginTurn(TurnStartMsg msg, TurnTimeline timeline)
        {
            LastTimeline = timeline;
            Calls.Add("begin:" + msg.TurnId);
        }

        public void Intro(TurnStartMsg msg, TurnTimeline timeline) => Calls.Add("intro:" + msg.TurnId);
        public void Reveal(CardRevealMsg msg, TurnTimeline timeline) => Calls.Add("reveal:" + msg.TurnId);
        public void Result(TurnResultMsg msg, TurnTimeline timeline) => Calls.Add("result:" + msg.TurnId);
        public void Finish(int turnId) => Calls.Add("finish:" + turnId);
        public void Abort(int turnId) => Calls.Add("abort:" + turnId);
    }

    public static class Msg
    {
        public static TurnTiming TestTiming() =>
            new TurnTiming { DurationMs = 20000, IntroAtMs = 5000, RevealAtMs = 9000, ResultAtMs = 15000, DoneTimeoutMs = 30000 };

        public static TurnStartMsg Start(int id, double durationMs = 20000, int players = 1)
        {
            var m = new TurnStartMsg { TurnId = id, DurationMs = durationMs, Split = players > 1, Type = "turn.start" };
            for (var i = 0; i < players; i++)
                m.Players.Add(new TurnPlayer { Slot = i, UserId = "u" + i, Name = "budi" + i, Role = "mid", IntroLineId = "intro.mid.01" });
            return m;
        }

        public static CardRevealMsg Reveal(int id) => new CardRevealMsg { TurnId = id, Type = "card.reveal", Cards = { new CardData { Slot = 0, Tier = "pro", Ovr = 84 } } };

        public static TurnResultMsg Result(int id) => new TurnResultMsg { TurnId = id, Type = "turn.result", Results = { new TurnResultData { Slot = 0, Outcome = "bench", Team = "epos" } } };
    }
}
