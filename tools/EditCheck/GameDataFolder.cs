using System;
using System.IO;
using System.Linq;
using System.Reflection;
using GameServer.Core;
using Microsoft.Data.Sqlite;
using Xunit;

/// <summary>The working folder of the tests that read the game data. LocalExile's paths are relative to its root, so it holds
/// copies: nothing of the checkout (the player's saves are in its data folder) is opened. One folder for all of them,
/// as ClientTables keeps the first client.db it opened for the whole process.</summary>
public sealed class GameDataFolder : IDisposable
{
    public const string Collection = "game data folder";

    readonly string _before = Directory.GetCurrentDirectory();

    public string Folder { get; } = Directory.CreateTempSubdirectory("atc-data").FullName;

    public GameDataFolder()
    {
        string root = typeof(GameDataFolder).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "LocalExileRoot").Value!;
        Directory.CreateDirectory(Path.Combine(Folder, "data"));
        foreach (string db in new[] { "client.db", "world.db" })
            File.Copy(Path.Combine(root, "data", db), Path.Combine(Folder, "data", db));
        Environment.SetEnvironmentVariable("Game_SQL_DIR", Path.Combine(root, "sql"));
        Directory.SetCurrentDirectory(Folder);
    }

    public void Dispose()
    {
        ClientTables.LoadAll();   // closes client.db, which otherwise stays open and keeps the folder
        SqliteConnection.ClearAllPools();
        Directory.SetCurrentDirectory(_before);
        Environment.SetEnvironmentVariable("Game_SQL_DIR", null);
        try { Directory.Delete(Folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

[CollectionDefinition(GameDataFolder.Collection)]
public sealed class GameDataCollection : ICollectionFixture<GameDataFolder>;
