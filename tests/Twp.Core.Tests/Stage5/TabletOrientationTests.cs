using Twp.Core.Mixes;
using Twp.Core.Settings;

namespace Twp.Core.Tests.Stage5;

/// <summary>
/// Stage 5 / T3.1–T3.2: the platform's orientation is for what is new; a phone-made settings file and its mixes read on a
/// tablet (landscape) keep "portrait", and the files are not touched by reading them.
/// </summary>
[Collection("Process-wide defaults")]
public class TabletOrientationTests
{
    [Fact]
    public void WhatExistsKeepsItsOrientationOnATablet()
    {
        var before = TwpSettings.PlatformOrientation;
        var dir = Directory.CreateTempSubdirectory("twp-t3-").FullName;
        try
        {
            var settingsFile = Path.Combine(dir, "settings.json");
            var mixesFile = Path.Combine(dir, "mixes.json");
            TwpSettings.PlatformOrientation = ImageOrientation.Portrait;   // made on a phone
            new SettingsStore(settingsFile).Save(TwpSettings.ForNewInstall());
            var mixes = new MixStore(mixesFile);
            Assert.Equal(MixError.None, mixes.Create("Mine", new MixRule { Count = 5, Orientation = ImageOrientation.Portrait }, auto: true).Error);
            var settingsBytes = File.ReadAllBytes(settingsFile);
            var mixesBytes = File.ReadAllBytes(mixesFile);

            TwpSettings.PlatformOrientation = ImageOrientation.Landscape;  // the same files on a tablet
            var read = new SettingsStore(settingsFile).LoadOrCreate();
            Assert.Equal((ImageOrientation.Portrait, ImageOrientation.Portrait), (read.LatestOrientation, read.KeywordOrientation));
            Assert.Equal(ImageOrientation.Portrait, new MixStore(mixesFile).All.Single().Rule!.Orientation);
            Assert.Equal(settingsBytes, File.ReadAllBytes(settingsFile));  // byte for byte, until something is saved
            Assert.Equal(mixesBytes, File.ReadAllBytes(mixesFile));

            // What is new takes the tablet's.
            Assert.Equal(ImageOrientation.Landscape, TwpSettings.ForNewInstall().LatestOrientation);
        }
        finally
        {
            TwpSettings.PlatformOrientation = before;
            Directory.Delete(dir, recursive: true);
        }
    }
}
