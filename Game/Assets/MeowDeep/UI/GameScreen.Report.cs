using UnityEngine;

namespace MeowDeep
{
    // The window with the result and the statistics of a finished run. It opens in the lobby once the cat can move
    // again: after the final cut scene on a victory, after the return to the lobby on a defeat.
    public sealed partial class GameScreen
    {
        // The last report this screen has opened or skipped; -1 until the first state of a session is seen,
        // so a cat joining a lobby does not see the report of a run it missed.
        int seenReport = -1;
        RunReport shownReport;

        static readonly Color Defeat = new Color(.86f, .38f, .3f);

        void WatchReport()
        {
            var state = Expedition.I?.State;
            if (scene == "Menu" || state?.report == null) { seenReport = -1; return; }
            int number = state.report.number;
            if (seenReport < 0 || number < seenReport) { seenReport = number; return; }
            if (number == seenReport || scene != "Lobby" || state.phase != "Lobby" || state.transitioning ||
                !WorldMap.Current || page != ScreenPage.Play || ScreenCinema.BlocksInput) return;
            seenReport = number;
            shownReport = state.report;
            Show(ScreenPage.Report);
        }

        void ReportPanel()
        {
            var report = shownReport ?? new RunReport();
            var tally = report.tally ?? new RunTally();
            Panel("Итоги забега", 560, maxWidth: 560);
            Text(Row(52), report.won ? "Победа" : "Поражение", 44, report.won ? Brass : Defeat, TextAnchor.MiddleCenter, true);
            int floor = Mathf.Clamp(report.floor, 1, 5);
            Note(report.won ? "Отряд прошёл все пять этажей и вернулся с артефактом."
                : "Отряд пал на этаже " + floor + ", «" + GameIdentity.Floors[floor] + "».", 40);
            StatLine("Сложность", report.difficulty.ToString());
            StatLine("Этажей пройдено", (report.won ? 5 : floor - 1) + " из 5");
            StatLine("Время в подземелье", RunReport.Clock(tally.seconds));
            StatLine("Открыто сундуков", tally.chests.ToString());
            StatLine("Найдено монет", tally.coins.ToString());
            StatLine("Оглушено врагов", tally.stuns.ToString());
            StatLine("Котов пало", tally.falls.ToString());
            ActionRow("report/close", "Продолжить", () => Show(ScreenPage.Play));
        }

        void StatLine(string label, string value)
        {
            var line = Row(30);
            Text(line, label, 20, Muted);
            Text(line, value, 20, Paper, TextAnchor.MiddleRight, true);
        }
    }
}
