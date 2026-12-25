using Nardy.Core;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception($"Ошибка: {name}");
    Console.WriteLine($"✓ {name}");
    passed++;
}
Game New(Variant v = Variant.Short) => new(Position.Initial(v, Opponent.Local));
Game Puzzle(int[] board, int bar = 0, Variant v = Variant.Short)
{
    if (board.All(n => n >= 0)) board[23] = -1;
    var p = new Position
    {
        Board = board,
        Bar = [bar, 0],
        Variant = v,
        Off = [15 - board.Sum(n => Math.Max(n, 0)) - bar, 15 + board.Sum(n => Math.Min(n, 0))]
    };
    return new(p);
}
var game = New();
Check(game.Current.Pips(Side.White) == 167 && game.Current.Pips(Side.Black) == 167, "Старт коротких нард");
game.Roll(4, 4);
Check(game.Current.Dice.Length == 4, "Четыре шага за дубль");
try { game.EndTurn(); throw new Exception(); } catch (InvalidOperationException) { Check(true, "Запрет пропуска"); }
game.Play(game.Choices[0]);
string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
try
{
    game.Save(path, true);
    var copy = Game.Load(path, out bool dark);
    Check(dark && copy.Choices.SequenceEqual(game.Choices) && copy.Current.Board.SequenceEqual(game.Current.Board),
        "Загрузка в середине хода");
    copy.Undo();
    Check(copy.Current.Board.SequenceEqual(New().Current.Board), "Отмена после загрузки");
}
finally { File.Delete(path); }

int[] b = new int[24];
b[23] = -2; b[22] = -1; b[9] = 2;
game = Puzzle(b, 1);
game.Roll(1, 2);
Check(game.Choices.SequenceEqual([new Move(Move.Bar, 22, 2)]), "Приоритет бара и закрытый пункт");
game.Play(game.Choices[0]);
Check(game.Current.Bar.SequenceEqual([0, 1]) && game.Current.Board[22] == 1, "Выбивание одиночной шашки");
b[22] = -2;
game = Puzzle(b, 1);
game.Roll(1, 2);
Check(game.CanEnd, "Нет вариантов входа");
b = new int[24]; b[0] = 1;
game = Puzzle(b); game.Roll(1, 6);
Check(game.Choices.Single().Die == 6, "Приоритет большей кости");
game.Play(game.Choices[0]);
Check(game.Current.Winner == Side.White, "Победа");
b = new int[24]; b[6] = 1; b[0] = 1;
game = Puzzle(b); game.Roll(5, 6);
Check(game.Choices.All(m => m.To != Move.Off), "Запрет снятия до сбора в доме");
b = new int[24]; b[5] = 1; b[4] = -2;
game = Puzzle(b); game.Roll(1, 6);
Check(game.Choices.Single().Die == 6, "Точное снятие");
b = new int[24]; b[5] = 1;
game = Puzzle(b); game.Roll(1, 6);
Check(game.Choices.Single().Die == 1, "Использование обеих костей обязательно");
game = New(Variant.Long); game.Roll(1, 2);
game.Play(game.Choices[0]);
Check(game.Choices.All(m => m.From != 23), "Одна шашка с головы");
foreach (int die in new[] { 3, 4, 6 })
{
    game = New(Variant.Long); game.Roll(die, die);
    while (game.Choices.Count > 0) game.Play(game.Choices[0]);
    Check(game.Current.FromHead == 2, $"Исключение первого хода {die}–{die}");
}
b = new int[24]; b[11] = -15; b[10] = 1;
for (int i = 4; i <= 8; i++) b[i] = 1;
game = Puzzle(b, 0, Variant.Long); game.Roll(1, 2);
Check(!game.Choices.Contains(new(10, 9, 1)), "Нельзя полностью запереть соперника");
b[11] = -14; b[2] = -1;
game = Puzzle(b, 0, Variant.Long); game.Roll(1, 2);
Check(game.Choices.Contains(new(10, 9, 1)), "Шесть пунктов разрешены, если соперник прошёл");

var rng = new Random(2026);
var bot = new Robot();
foreach (var variant in Enum.GetValues<Variant>())
{
    for (int test = 0; test < 12; test++)
    {
        game = New(variant);
        while (game.Current.Winner == null && game.Current.TurnNumber < 1000)
        {
            game.Roll(rng.Next(1, 7), rng.Next(1, 7));
            while (game.Choices.Count > 0)
            {
                game.Play(bot.Choose(game));
                game.Current.Validate();
            }
            if (game.CanEnd) game.EndTurn();
        }
        if (game.Current.Winner == null) throw new Exception("Партия не завершена");
    }
    Check(true, $"12 полных партий роботов с проверкой каждой позиции ({variant})");
}
// Автоматическая смена игрока и часы.
game = New();
game.Advance();
game.Elapse(90000);
Check(!game.Timed && game.Current.Turn == Side.White && game.Current.Roll.Length == 2, "Автобросок без таймера");
game = New();
game.SetTimer(10);
game.Roll(4, 4);
game.Elapse(3000);
game.PlayAutomatic(game.Choices[0]);
Check(game.Current.Dice.Length == 3 && game.RemainingMs == 7000, "Дубль расходует одно общее время");
game.Undo();
Check(game.RemainingMs == 7000 && game.Current.Dice.Length == 4, "Отмена не возвращает время");
for (int i = 0; i < 4; i++) game.PlayAutomatic(bot.Choose(game));
Check(game.Current.Turn == Side.Black && game.Current.Roll.Length == 2 && game.RemainingMs == 10000
    && !game.CanUndo && !game.LastTurnExpired, "Автопереход после четвёртого шага");
game = New(Variant.Long);
game.SetTimer(15);
game.Roll(1, 2);
game.PlayAutomatic(game.Choices[0]);
game.Elapse(14999);
var played = game.Current.Board.ToArray();
try
{
    game.Save(path, true);
    game = Game.Load(path, out _);
    Check(game.TurnSeconds == 15 && game.RemainingMs == 1 && game.CanUndo, "Сохраняются ход и точный остаток времени");
    game.Elapse(1);
    Check(game.LastTurnExpired && game.Current.Turn == Side.Black && game.Current.Board.SequenceEqual(played)
        && game.RemainingMs == 15000 && game.Current.Roll.Length == 2, "При истечении времени сохраняются сделанные шаги");
    game.SetTimer(0);
    game.Elapse(999999);
    Check(!game.Timed && game.Current.Turn == Side.Black, "Отключение таймера");
    File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
    {
        Version = 1, Start = Position.Initial(Variant.Long, Opponent.Local), Steps = Array.Empty<Move>(), Dark = true
    }));
    game = Game.Load(path, out bool oldDark);
    game.Advance();
    Check(oldDark && !game.Timed && game.Current.Roll.Length == 2, "Сохранение версии 1.0 без параметров времени");
}
finally { File.Delete(path); }
b = new int[24]; b[23] = -2; b[22] = -2; b[9] = 2;
game = Puzzle(b, 1);
game.Roll(1, 2);
game.Advance();
Check(game.Current.Turn == Side.Black && game.Current.Roll.Length == 2 && !game.LastTurnExpired, "Автопропуск заблокированного хода");
b = new int[24]; b[0] = 1;
game = Puzzle(b);
game.SetTimer(5);
game.Roll(1, 6);
game.PlayAutomatic(game.Choices.Single());
game.Elapse(5500);
game.Advance();
Check(game.Current.Winner == Side.White && game.Current.Turn == Side.White && game.Current.Off[0] == 15, "После победы таймер не передаёт ход");
Console.WriteLine($"Успешно: {passed}");
