using System.Xml.Linq;
using ClassTetris.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ClassTetris.Tests;

[TestClass]
public sealed class HighScoreStoreTests
{
    private string _dir = null!;
    private HighScoreStore _store = null!;
    private string SavePath => Path.Combine(_dir, HighScoreStore.FileName);

    [TestInitialize]
    public void UseIsolatedDirectory()
    {
        _dir = Path.Combine(Path.GetTempPath(), "ClassTetris-tests-" + Guid.NewGuid().ToString("N"));
        _store = new HighScoreStore(_dir);
    }

    [TestCleanup]
    public void CleanDirectory()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [TestMethod]
    public void MissingFileStartsAtZeroAndARecordCanBeReadAfterRestart()
    {
        Assert.AreEqual(new HighScoreResult(0), _store.Load());
        Assert.AreEqual(new HighScoreResult(400), _store.Save(400));
        Assert.AreEqual("400", XDocument.Load(SavePath).Root?.Value);
        Assert.AreEqual(new HighScoreResult(400), new HighScoreStore(_dir).Load());
        Assert.AreEqual(new HighScoreResult(400), _store.Save(100));
        Assert.AreEqual(400L, _store.Load().Score);
    }

    [DataTestMethod]
    [DataRow("<broken")]
    [DataRow("<HighScore>-2</HighScore>")]
    [DataRow("<!DOCTYPE HighScore [<!ENTITY bad '500'>]><HighScore>&bad;</HighScore>")]
    public void BadXmlDoesNotThrowAndCanBeReplaced(string contents)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SavePath, contents);
        var invalid = _store.Load();
        Assert.AreEqual(0L, invalid.Score);
        Assert.IsNotNull(invalid.Notice);
        Assert.AreEqual(new HighScoreResult(700), _store.Save(700));
        Assert.AreEqual(new HighScoreResult(700), _store.Load());
    }

    [TestMethod]
    public void MaximumSupportedScoreRoundTripsWithoutOverflow()
    {
        Assert.AreEqual(new HighScoreResult(long.MaxValue), _store.Save(long.MaxValue));
        Assert.AreEqual(new HighScoreResult(long.MaxValue), new HighScoreStore(_dir).Load());
        Assert.AreEqual(long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
            XDocument.Load(SavePath).Root?.Value);
    }

    [DataTestMethod]
    [DataRow("<HighScore>9223372036854775808</HighScore>")]
    [DataRow("<HighScore>1.5</HighScore>")]
    [DataRow("<HighScore>0x64</HighScore>")]
    [DataRow("<HighScore></HighScore>")]
    public void OutOfRangeOrNonDecimalScoresAreTreatedAsDamaged(string contents)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SavePath, contents);

        var loaded = _store.Load();

        Assert.AreEqual(0L, loaded.Score);
        Assert.IsNotNull(loaded.Notice);
        Assert.AreEqual(new HighScoreResult(100), _store.Save(100));
        Assert.AreEqual(new HighScoreResult(100), _store.Load());
    }

    [TestMethod]
    public void OccupiedFileIsNotOverwrittenAndCanRecoverOnRetry()
    {
        _store.Save(200);
        using (File.Open(SavePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.IsNotNull(_store.Load().Notice);
            var failed = _store.Save(300);
            Assert.AreEqual(300L, failed.Score);
            Assert.IsNotNull(failed.Notice);
        }
        Assert.AreEqual(new HighScoreResult(200), _store.Load());
        Assert.AreEqual(new HighScoreResult(300), _store.Save(300));
    }

    [TestMethod]
    public void TryingToUseAFileAsTheSaveDirectoryReportsFailure()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "not-a-directory");
        File.WriteAllText(file, "keep me");
        var failed = new HighScoreStore(file).Save(900);
        Assert.AreEqual(900L, failed.Score);
        Assert.IsNotNull(failed.Notice);
        Assert.AreEqual("keep me", File.ReadAllText(file));
    }

    [TestMethod]
    public void ReadOnlyWindowsSaveStaysIntactWhenReplacementFails()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows file attributes only.");
        _store.Save(200);
        File.SetAttributes(SavePath, FileAttributes.ReadOnly);
        try
        {
            Assert.AreEqual(new HighScoreResult(200), _store.Load());
            Assert.IsNotNull(_store.Save(400).Notice);
            Assert.AreEqual(new HighScoreResult(200), _store.Load());
            Assert.AreEqual(1, Directory.GetFiles(_dir).Length);
        }
        finally { File.SetAttributes(SavePath, FileAttributes.Normal); }
    }
}
