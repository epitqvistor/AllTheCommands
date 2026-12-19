#nullable enable
// /recipes_unlock [campaign | all]: unlock the crafting bench recipes a character would find on the way. Compiled by
// LocalExile's ModHost against the live Gateway, like AllTheCommandsLocalExileEntry.cs; the rules are RecipeUnlocks.cs.
//
// A recipe is a league quest flag (RecipeUnlockDisplay RecipeId), saved for the account in the league, that the Bench
// module sets when the character clicks its plaque (RecipeUnlockObjects) in the area. Skipping the acts with commands
// never visits those areas, so the campaign recipes stay locked. This sets the same flags the same way the plaque does
// (BenchModule.UnlockRecipes): Game.SetLeagueQuestFlags, which saves them and shows the client's unlock notice.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Modding;

public static class RecipeUnlockGatewayCommand
{
    public const string Usage = "/recipes_unlock [campaign | all] (dev: unlock the crafting bench recipes of the campaign, or with all also the Labyrinth and map ones, saved for the league)";

    public static IDisposable Register(string owner, ServerAccess access) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.RecipesUnlockCommand, Usage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.RecipesUnlock) is { } refusal
                ? player.Commands!.Reply(refusal)
                : UnlockAsync(player, args));

    private static async Task UnlockAsync(Player player, IReadOnlyList<string> args)
    {
        if (RecipeUnlocks.ParseScope(args) is not { } scope) { await player.Commands!.Reply("Usage: " + Usage); return; }
        if (Game.HardcoreProgressBlocked(player)) { await player.Commands!.Reply("This character cannot gain league progress: nothing was unlocked."); return; }
        if (Program.Bench is not { } bench) { await player.Commands!.Reply("No crafting bench data: nothing was unlocked."); return; }

        var ids = RecipeUnlocks.Select(bench.RecipeUnlocks.Select(u => (u.RecipeId, u.UnlockAreaId)), scope);
        if (scope == RecipeUnlocks.Scope.All)
            ids = [.. ids.Concat(bench.UnlockObjects.Select(o => o.RecipeId).Where(id => id > 0)).Distinct()];
        var stash = Game.PersonalStashOf(player);
        var saved = stash.LeagueQuestFlags.ToHashSet();
        List<int> fresh = [.. ids.Where(id => !saved.Contains(id))];
        // As BenchModule.UnlockRecipes: flags the character already has (published at area entry) are only saved.
        if (fresh.Any(id => !player.Character.LeagueQuestFlags.Contains(id))) await Game.SetLeagueQuestFlags(player, fresh);
        else if (fresh.Count > 0) stash.ChangeLeagueQuestFlags(fresh, on: true);

        string what = scope == RecipeUnlocks.Scope.All ? "crafting" : "campaign crafting";
        await player.Commands!.Reply($"{fresh.Count} {what} recipe(s) unlocked, {ids.Count - fresh.Count} already known ({ids.Count} in all).");
    }
}
