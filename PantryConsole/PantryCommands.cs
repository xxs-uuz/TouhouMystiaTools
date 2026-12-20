using System;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;
using System.Linq;

namespace Mystia.Pantry;

internal enum Stock { Ingredient, Drink, Dish }

internal static class PantryCommands
{
    internal static readonly string[] Labels = { "食材", "酒水", "成品料理" };
    private static readonly string[] Names = { "mi-ingredients", "mi-drinks", "mi-dishes" };

    internal static bool Register(RootCommand root, Action<Stock,int> run, Action<string> error)
    {
        if (root.Children.OfType<IdentifierSymbol>().Any(s =>
            s.Aliases.Any(a => Names.Contains(a, StringComparer.OrdinalIgnoreCase))))
            return false;

        for (int i = 0; i < Names.Length; i++)
        {
            var kind = (Stock)i;
            var qty = new Argument<string>("数量", "每种增加 1 至 300 份") { Arity = ArgumentArity.ExactlyOne };
            var cmd = new Command(Names[i], "单机：增加所有" + Labels[i]);
            cmd.AddArgument(qty);
            cmd.SetHandler((InvocationContext ctx) =>
            {
                var text = ctx.ParseResult.GetValueForArgument(qty);
                if (text == null || text.Length == 0 || text.Any(c => c < '0' || c > '9') ||
                    !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ||
                    n < 1 || n > 300)
                    error("数量须为 1 至 300 的整数；未发放任何物品。");
                else run(kind, n);
            });
            root.AddCommand(cmd);
        }
        return true;
    }
}
