using ClassTetris.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ClassTetris.Tests;

[TestClass]
public sealed class ProgressStoreTests
{
    private string _directory = null!;
    private string SavePath => Path.Combine(_directory, ProgressStore.FileName);

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory("ClassTetris-progress-test-").FullName;

    [TestCleanup]
    public void CleanDirectory()
    {
        if (File.Exists(SavePath)) File.SetAttributes(SavePath, FileAttributes.Normal);
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    [TestMethod]
    public void MissingAutosaveLoadsSilentlyAndClearIsIdempotent()
    {
        var store = new ProgressStore(_directory);

        Assert.AreEqual((null, null), store.Load());
        Assert.IsNull(store.Clear());
        Assert.IsNull(store.Clear());
    }

    [TestMethod]
    public void ReadOnlyAutosaveCannotBeReplacedAndOldRoundSurvives()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows file attributes only.");
        var store = new ProgressStore(_directory);
        Assert.IsNull(store.Save(new LiveRound(GameMode.Solo, 7)));
        File.SetAttributes(SavePath, FileAttributes.ReadOnly);

        Assert.AreEqual(7, store.Load().Round?.Round.Seed);
        Assert.IsNotNull(store.Save(new LiveRound(GameMode.Solo, 8)));
        Assert.AreEqual(7, store.Load().Round?.Round.Seed);
        Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
    }

    [TestMethod]
    public void FileUsedAsSaveDirectoryReportsFailureWithoutBeingOverwritten()
    {
        string blocked = Path.Combine(_directory, "not-a-directory");
        File.WriteAllText(blocked, "keep me");
        var store = new ProgressStore(blocked);

        Assert.IsNull(store.Load().Round);
        Assert.IsNotNull(store.Save(new LiveRound(GameMode.Solo, 7)));
        Assert.AreEqual("keep me", File.ReadAllText(blocked));
    }

    [TestMethod]
    public void InvalidPathCharactersReportErrorsInsteadOfThrowing()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows invalid path characters only.");
        var store = new ProgressStore("invalid\0save-path");

        Assert.IsNull(store.Load().Round);
        Assert.IsNotNull(store.Save(new LiveRound(GameMode.Solo, 7)));
        Assert.IsNotNull(store.Clear());
    }
}