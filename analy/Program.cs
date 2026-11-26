using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpenseAnalytics;

public record Expense(int Id, DateOnly Date, string Category, string Description, decimal Amount);

public record ExpenseDraft(DateOnly Date, string Category, string Description, decimal Amount);

public record ExpenseCriteria(
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? Category,
    decimal? MinAmount);

public record CategoryTotal(string Category, decimal Total);

public record DailyTotal(DateOnly Date, decimal Total, decimal RunningTotal);

public record ExpenseReport(
    int Count,
    decimal TotalAmount,
    decimal? AverageAmount,
    List<CategoryTotal> CategoryTotals,
    List<Expense> TopExpenses,
    List<DailyTotal> DailyTotals);

public static class Functional
{
    public static Predicate<T> AllOf<T>(IReadOnlyList<Predicate<T>> predicates)
    {
        var copy = new List<Predicate<T>>(predicates);
        return value =>
        {
            foreach (var predicate in copy)
            {
                if (!predicate(value))
                {
                    return false;
                }
            }
            return true;
        };
    }

    public static List<string> ValidateAll<T>(T value, IReadOnlyList<Func<T, string?>> rules)
    {
        var errors = new List<string>();
        foreach (var rule in rules)
        {
            var error = rule(value);
            if (error is not null)
            {
                errors.Add(error);
            }
        }
        return errors;
    }

    public static (TState FinalState, List<TResult> Items) MapAccum<T, TState, TResult>(
        IEnumerable<T> source,
        TState initialState,
        Func<TState, T, (TState NextState, TResult Item)> step)
    {
        var state = initialState;
        var items = new List<TResult>();
        foreach (var element in source)
        {
            var (nextState, item) = step(state, element);
            state = nextState;
            items.Add(item);
        }
        return (state, items);
    }

    public static List<T> AppendImmutable<T>(IReadOnlyList<T> source, T item)
    {
        var result = new List<T>(source.Count + 1);
        foreach (var element in source)
        {
            result.Add(element);
        }
        result.Add(item);
        return result;
    }
}

public static class ExpenseRules
{
    public static List<Func<ExpenseDraft, string?>> DraftRules() =>
        new()
        {
            draft => string.IsNullOrWhiteSpace(draft.Category)
                ? "Категория не должна быть пустой."
                : null,
            draft => string.IsNullOrWhiteSpace(draft.Description)
                ? "Описание не должно быть пустым."
                : null,
            draft => draft.Amount <= 0
                ? "Сумма должна быть больше нуля."
                : null,
        };
}

public static class ExpenseSelection
{
    public static Predicate<Expense> BuildPredicate(ExpenseCriteria criteria)
    {
        var predicates = new List<Predicate<Expense>>();

        if (criteria.StartDate is not null)
        {
            var start = criteria.StartDate.Value;
            predicates.Add(e => e.Date >= start);
        }

        if (criteria.EndDate is not null)
        {
            var end = criteria.EndDate.Value;
            predicates.Add(e => e.Date <= end);
        }

        if (criteria.Category is not null)
        {
            var category = criteria.Category.Trim();
            predicates.Add(e =>
                string.Equals(e.Category.Trim(), category, StringComparison.OrdinalIgnoreCase));
        }

        if (criteria.MinAmount is not null)
        {
            var min = criteria.MinAmount.Value;
            predicates.Add(e => e.Amount >= min);
        }

        return Functional.AllOf(predicates);
    }

    public static List<Expense> Select(IReadOnlyList<Expense> expenses, ExpenseCriteria criteria)
    {
        var selection = BuildPredicate(criteria);
        return expenses.Where(e => selection(e)).ToList();
    }
}

public static class ExpenseReportBuilder
{
    public static ExpenseReport Build(IReadOnlyList<Expense> expenses)
    {
        var count = expenses.Count;
        var total = expenses.Sum(e => e.Amount);
        var average = count == 0 ? (decimal?)null : total / count;

        var categoryTotals = expenses
            .GroupBy(e => e.Category.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new CategoryTotal(g.Key, g.Sum(e => e.Amount)))
            .OrderByDescending(ct => ct.Total)
            .ThenBy(ct => ct.Category, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var topExpenses = expenses
            .OrderByDescending(e => e.Amount)
            .ThenBy(e => e.Id)
            .Take(3)
            .ToList();

        var dailyGroups = expenses
            .GroupBy(e => e.Date)
            .Select(g => new { Date = g.Key, Total = g.Sum(e => e.Amount) })
            .OrderBy(x => x.Date)
            .ToList();

        var (_, dailyTotals) = Functional.MapAccum(
            dailyGroups,
            0m,
            (running, day) => (running + day.Total, new DailyTotal(day.Date, day.Total, running + day.Total)));

        return new ExpenseReport(count, total, average, categoryTotals, topExpenses, dailyTotals);
    }
}

public static class Program
{
    public static void Main()
    {
        var expenses = new List<Expense>
        {
            new(1, new DateOnly(2026, 10, 1), "Продукты", "Покупки в магазине", 1800m),
            new(2, new DateOnly(2026, 10, 2), "Транспорт", "Проезд", 150m),
            new(3, new DateOnly(2026, 10, 3), "Развлечения", "Кино", 700m),
            new(4, new DateOnly(2026, 10, 4), "Продукты", "Покупки на рынке", 1200m),
            new(5, new DateOnly(2026, 10, 5), "Образование", "Книга", 1600m),
            new(6, new DateOnly(2026, 10, 6), "Транспорт", "Такси", 600m),
            new(7, new DateOnly(2026, 10, 7), "Развлечения", "Концерт", 2500m),
            new(8, new DateOnly(2026, 10, 8), "Продукты", "Кофе", 250m),
        };

        while (true)
        {
            Console.WriteLine();
            Console.WriteLine("1 - Показать все расходы");
            Console.WriteLine("2 - Добавить расход");
            Console.WriteLine("3 - Отобрать расходы");
            Console.WriteLine("4 - Сформировать отчёт");
            Console.WriteLine("0 - Завершить работу");
            Console.Write("Выберите команду: ");
            var command = Console.ReadLine();

            switch (command)
            {
                case "1":
                    ShowExpenses(expenses);
                    break;
                case "2":
                    expenses = AddExpense(expenses);
                    break;
                case "3":
                    ShowFiltered(expenses);
                    break;
                case "4":
                    ShowReport(expenses);
                    break;
                case "0":
                    return;
                default:
                    Console.WriteLine("Неизвестная команда.");
                    break;
            }
        }
    }

    private static void ShowExpenses(IReadOnlyList<Expense> expenses)
    {
        var ordered = expenses
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Id)
            .ToList();

        if (ordered.Count == 0)
        {
            Console.WriteLine("Список расходов пуст.");
            return;
        }

        foreach (var e in ordered)
        {
            Console.WriteLine($"{e.Id} | {e.Date:dd.MM.yyyy} | {e.Category} | {e.Description} | {e.Amount}");
        }
    }

    private static List<Expense> AddExpense(IReadOnlyList<Expense> expenses)
    {
        Console.Write("Дата (dd.MM.yyyy): ");
        var dateInput = Console.ReadLine();
        if (!DateOnly.TryParseExact(dateInput, "dd.MM.yyyy", out var date))
        {
            Console.WriteLine("Ошибка: некорректная дата.");
            return new List<Expense>(expenses);
        }

        Console.Write("Категория: ");
        var category = Console.ReadLine() ?? "";

        Console.Write("Описание: ");
        var description = Console.ReadLine() ?? "";

        Console.Write("Сумма: ");
        var amountInput = Console.ReadLine();
        if (!decimal.TryParse(amountInput, out var amount))
        {
            Console.WriteLine("Ошибка: некорректный формат суммы.");
            return new List<Expense>(expenses);
        }

        var draft = new ExpenseDraft(date, category, description, amount);
        var errors = Functional.ValidateAll(draft, ExpenseRules.DraftRules());
        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                Console.WriteLine($"Ошибка: {error}");
            }
            return new List<Expense>(expenses);
        }

        var nextId = expenses.Count == 0 ? 1 : expenses.Max(e => e.Id) + 1;
        var expense = new Expense(nextId, draft.Date, draft.Category, draft.Description, draft.Amount);
        var updated = Functional.AppendImmutable(expenses, expense);
        Console.WriteLine($"Расход добавлен с Id = {nextId}.");
        return updated;
    }

    private static void ShowFiltered(IReadOnlyList<Expense> expenses)
    {
        var criteria = ReadCriteria();
        if (criteria is null)
        {
            return;
        }

        var selected = ExpenseSelection.Select(expenses, criteria);
        if (selected.Count == 0)
        {
            Console.WriteLine("Нет совпадений.");
            return;
        }

        var ordered = selected
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Id)
            .ToList();

        foreach (var e in ordered)
        {
            Console.WriteLine($"{e.Id} | {e.Date:dd.MM.yyyy} | {e.Category} | {e.Description} | {e.Amount}");
        }

        Console.WriteLine($"Итого: {selected.Sum(e => e.Amount)}");
    }

    private static void ShowReport(IReadOnlyList<Expense> expenses)
    {
        var criteria = ReadCriteria();
        if (criteria is null)
        {
            return;
        }

        var selected = ExpenseSelection.Select(expenses, criteria);
        var report = ExpenseReportBuilder.Build(selected);

        Console.WriteLine($"Количество: {report.Count}");
        Console.WriteLine($"Общая сумма: {report.TotalAmount}");
        Console.WriteLine($"Средняя сумма: {(report.AverageAmount is null ? "нет данных" : report.AverageAmount.Value.ToString())}");

        Console.WriteLine("Суммы по категориям:");
        if (report.CategoryTotals.Count == 0)
        {
            Console.WriteLine("  (пусто)");
        }
        else
        {
            foreach (var ct in report.CategoryTotals)
            {
                Console.WriteLine($"  {ct.Category}: {ct.Total}");
            }
        }

        Console.WriteLine("Три крупнейших расхода:");
        if (report.TopExpenses.Count == 0)
        {
            Console.WriteLine("  (пусто)");
        }
        else
        {
            foreach (var e in report.TopExpenses)
            {
                Console.WriteLine($"  Id {e.Id}: {e.Amount} ({e.Category})");
            }
        }

        Console.WriteLine("Дневные суммы и накопленный итог:");
        if (report.DailyTotals.Count == 0)
        {
            Console.WriteLine("  (пусто)");
        }
        else
        {
            foreach (var dt in report.DailyTotals)
            {
                Console.WriteLine($"  {dt.Date:dd.MM.yyyy}: {dt.Total} | накоплено: {dt.RunningTotal}");
            }
        }
    }

    private static ExpenseCriteria? ReadCriteria()
    {
        while (true)
        {
            Console.Write("Дата начала (dd.MM.yyyy, пусто - без ограничения): ");
            var startInput = Console.ReadLine();
            DateOnly? start = null;
            if (!string.IsNullOrWhiteSpace(startInput))
            {
                if (!DateOnly.TryParseExact(startInput, "dd.MM.yyyy", out var startDate))
                {
                    Console.WriteLine("Ошибка: некорректная дата начала.");
                    continue;
                }
                start = startDate;
            }

            Console.Write("Дата окончания (dd.MM.yyyy, пусто - без ограничения): ");
            var endInput = Console.ReadLine();
            DateOnly? end = null;
            if (!string.IsNullOrWhiteSpace(endInput))
            {
                if (!DateOnly.TryParseExact(endInput, "dd.MM.yyyy", out var endDate))
                {
                    Console.WriteLine("Ошибка: некорректная дата окончания.");
                    continue;
                }
                end = endDate;
            }

            if (start is not null && end is not null && start > end)
            {
                Console.WriteLine("Ошибка: дата начала позже даты окончания. Повторите ввод.");
                continue;
            }

            Console.Write("Категория (пусто - без ограничения): ");
            var categoryInput = Console.ReadLine();
            string? category = string.IsNullOrWhiteSpace(categoryInput) ? null : categoryInput;

            Console.Write("Минимальная сумма (пусто - без ограничения): ");
            var minInput = Console.ReadLine();
            decimal? minAmount = null;
            if (!string.IsNullOrWhiteSpace(minInput))
            {
                if (!decimal.TryParse(minInput, out var min))
                {
                    Console.WriteLine("Ошибка: некорректный формат минимальной суммы.");
                    continue;
                }
                minAmount = min;
            }

            return new ExpenseCriteria(start, end, category, minAmount);
        }
    }
}