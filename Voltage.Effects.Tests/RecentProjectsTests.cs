using System.IO;
using NUnit.Framework;
using Voltage.Editor.ProjectFile;

namespace Voltage.Effects.Tests;

[TestFixture]
public class RecentProjectsTests
{
    [Test]
    public void One_project_spelled_two_ways_is_listed_once_and_missing_ones_are_dropped()
    {
        var root = Directory.CreateTempSubdirectory("voltage-recent-");
        try
        {
            var project = Path.Combine(root.FullName, "Game", "Game.voltage");
            Directory.CreateDirectory(Path.GetDirectoryName(project)!);
            File.WriteAllText(project, "{}");
            var missing = Path.Combine(root.FullName, "Gone", "Gone.voltage");

            var stored = string.Join("|", project, project.Replace('\\', '/'), missing);

            Assert.That(ProjectManager.ParseRecentProjects(stored), Is.EqualTo(new[] { Path.GetFullPath(project) }));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
