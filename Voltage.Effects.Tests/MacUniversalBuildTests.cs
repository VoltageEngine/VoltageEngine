using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Voltage.Editor.Builders;

namespace Voltage.Effects.Tests;

[TestFixture, Platform("MacOsX")]
public class MacUniversalBuildTests
{
	private string _root, _intel, _arm;

	[SetUp]
	public void Publish_one_system_tool_per_processor()
	{
		_root = Path.Combine(Path.GetTempPath(), "voltage-universal-" + Guid.NewGuid().ToString("N"));
		_intel = Directory.CreateDirectory(Path.Combine(_root, "intel")).FullName;
		_arm = Directory.CreateDirectory(Path.Combine(_root, "arm")).FullName;
		Lipo("/bin/ls", "-thin", "x86_64", "-output", Path.Combine(_intel, "Game"));
		Lipo("/bin/ls", "-thin", "arm64e", "-output", Path.Combine(_arm, "Game"));
		foreach (var publish in new[] { _intel, _arm })
		{
			File.Copy("/bin/ls", Path.Combine(publish, "libshared.dylib"));
			File.WriteAllText(Path.Combine(publish, "ProjectSettings.json"), "{}");
		}
	}

	[TearDown]
	public void Delete_the_publishes() => Directory.Delete(_root, true);

	[Test]
	public void Merging_gives_one_executable_for_both_processors_and_leaves_shared_files_alone()
	{
		Assert.That(MacAppBundler.Merge(_intel, _arm), Is.True);

		Assert.That(Lipo(Path.Combine(_intel, "Game"), "-archs").Split(' '), Is.EquivalentTo(new[] { "x86_64", "arm64e" }));
		Assert.That(File.ReadAllBytes(Path.Combine(_intel, "libshared.dylib")), Is.EqualTo(File.ReadAllBytes("/bin/ls")));
		Assert.That(Directory.GetFiles(_intel).Select(Path.GetFileName), Is.EquivalentTo(new[] { "Game", "libshared.dylib", "ProjectSettings.json" }));
	}

	[TestCase(true), TestCase(false)]
	public void A_library_published_for_one_processor_stops_the_build(bool intelOnly)
	{
		File.Copy("/bin/ls", Path.Combine(intelOnly ? _intel : _arm, "libplugin.dylib"));
		Assert.That(MacAppBundler.Merge(_intel, _arm), Is.False);
	}

	private static string Lipo(params string[] arguments)
	{
		var info = new ProcessStartInfo("/usr/bin/lipo") { UseShellExecute = false, RedirectStandardOutput = true };
		foreach (var argument in arguments)
			info.ArgumentList.Add(argument);
		using var process = Process.Start(info);
		var output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		Assert.That(process.ExitCode, Is.Zero);
		return output.Trim();
	}
}
