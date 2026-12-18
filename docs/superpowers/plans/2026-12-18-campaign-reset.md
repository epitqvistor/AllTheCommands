# Campaign reset commands: plan

Spec: docs/superpowers/specs/2026-12-18-campaign-reset-design.md

1. `src/Server/CampaignReset.cs` (pure, tested in `tests/Server.Tests/CampaignResetTests.cs`):
   `ParseAct(IReadOnlyList<string> args, int min) -> int?` (one whole number, min..10),
   `QuestFlagAct(string flag) -> int?`, `IsCampaignArea(string areaId) -> bool`, `Keeps(int areaAct, int act) -> bool`
   (act 10 keeps 11).
2. `src/Server/CampaignResetGatewayCommand.cs` (loose, ModHost): registers both commands, gated by
   `Handler.WaypointsReset` / `Handler.QuestsReset` (= "item"); compiled by EntryCheck.
3. Shared constants, `ServerAccess`, entry registration, csproj Compile Remove/None, `HandlerCommandsTests.Typed`.
4. Client catalog: two Custom entries ("Reset Waypoints to Act", "Reset Quests to Act"), destructive, number param;
   catalog tests; README; version 2.13.0 (Experimental 2.10.5).
5. Port to Experimental, run all checks, test in game.
