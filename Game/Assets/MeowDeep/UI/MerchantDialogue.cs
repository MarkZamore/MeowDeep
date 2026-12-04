using System;

namespace MeowDeep
{
    internal enum MerchantCue { Open, Close, Greet }

    internal sealed class MerchantDialogue
    {
        static readonly string[][] Open = {
            new[] { "Как раз успели. Я ещё кассу не закрыла.", "Что вам в дорогу?", "Список с собой или по памяти соберёмся?", "Только с верстака. Можете брать в лапы.", "Подходите поближе, тут лампа лучше." },
            new[] { "Надень каску. Шучу. Каску уже купили.", "Вон ту гайку не тронь. На ней прилавок держится.", "Если в трубе застучит - говори громче." },
            new[] { "Тс-с. Торговаться тоже шёпотом.", "На книгу локти не ставь. Я до середины дочитала.", "Ценник на закладке. Страницу только не потеряй." },
            new[] { "Чай в кружке. В колбе тоже был чай. Вчера.", "Сумку сюда, на сухое. То пятно ещё шипит.", "Мерный стаканчик верни. Мне в нём сдачу отсчитывать." },
            new[] { "Вставай на ящик. Хвост хоть обсохнет.", "Верхняя полка - товар. Нижняя уже уплыла.", "Монеты клади в блюдце. Из щелей я их больше не вылавливаю." }
        };
        static readonly string[][] Close = {
            new[] { "Перед спуском карманы проверьте.", "Вернётесь - расскажете, как там внизу.", "Удачи. Всему отряду.", "Если что забыли, я до утра здесь.", "Дверь тихонько прикройте. Сквозит." },
            new[] { "Ключ под ногами увидишь - глянь, не гаечный ли. Мой пропал.", "Под люком пригнись. Я-то прохожу.", "Мастерскую найдёшь по стуку. Меня - по брани на этот стук." },
            new[] { "Так… На какой мыши я остановилась?", "Тихонько ступай. Тут даже у эха читательский билет.", "А библиотекарю ни слова, что я тут семечками шуршу." },
            new[] { "Если почуешь мяту - пригни уши. Потом обычно хлопает.", "Лапы вытри, пока следы не засветились.", "О, перестало булькать. Давно пора было снять с огня…" },
            new[] { "По светлой плитке иди. На зелёной лапы разъезжаются.", "Увидишь табуретку на плаву - толкни в мою сторону.", "На обратном пути гляди повыше. Вода поднимется - я на бочку пересяду." }
        };
        static readonly string[] RatOpen = { "Хвост уберу, и можно смотреть.", "За прилавком я хозяйка. По эту сторону мы с тобой в расчёте." };
        static readonly string[] RatClose = { "Бывай, усатый.", "Коли спросят, где взял, - у честной крысы." };
        static readonly string[] Greetings = { "Эй, усатый! У прилавка светлее.", "Пс-с! Глянь сюда, раз уж проходишь.", "О, покупатель! А я тут сама с собой торгуюсь." };

        readonly Random random = new Random();
        readonly int[,] previous = new int[5,3]; // One-based so zero means no previous line.

        internal string Pick(int floor, MerchantCue cue) => Pick(floor, cue, out _);

        // voice is a MeowAudio resource path: the lobby cat's own lines, or the floor rat's take of a floor or shared line.
        internal string Pick(int floor, MerchantCue cue, out string voice)
        {
            voice = null;
            if (floor < 0 || floor >= Open.Length || (floor == 0 && cue == MerchantCue.Greet)) return null;
            var lines = cue == MerchantCue.Greet ? Greetings : cue == MerchantCue.Open ? Open[floor] : Close[floor];
            var shared = floor == 0 || cue == MerchantCue.Greet ? Array.Empty<string>() : cue == MerchantCue.Open ? RatOpen : RatClose;
            int last = previous[floor,(int)cue];
            int index = random.Next(lines.Length + shared.Length - (last == 0 ? 0 : 1));
            if (last != 0 && index >= last - 1) index++;
            previous[floor,(int)cue] = index + 1;
            voice = Voice(floor, cue, index < lines.Length ? shared.Length + index : index - lines.Length);
            return index < lines.Length ? lines[index] : shared[index - lines.Length];
        }

        // Takes are numbered shared lines first, then the floor's own lines, as they were recorded.
        internal static string Voice(int floor, MerchantCue cue, int take) =>
            $"voice/merchant/{(floor == 0 ? "cat-lobby" : "rat-f" + floor)}-{cue.ToString().ToLowerInvariant()}-{take + 1:00}";
    }
}
