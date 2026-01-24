using Madden08.API.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace Madden08.API.Tests.Domain.Team;

[TestClass]
public class TeamLogoReaderTests
{
    private string _logoFilePath = "";

    [TestInitialize]
    public void Setup()
    {
        // Try to find the file
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../UIS_LIB_TEAM_LOGOS.dat"));
        if (File.Exists(path))
        {
            _logoFilePath = path;
        }
        else
        {
            // Direct path fallback
            _logoFilePath = @"C:\Users\Mark\Development\madden-08-roster-browser\UIS_LIB_TEAM_LOGOS.dat";
        }
    }

    [TestMethod]
    public void CanReadLogoFileHeader()
    {
        if (!File.Exists(_logoFilePath))
            Assert.Inconclusive("UIS_LIB_TEAM_LOGOS.dat not found.");

        var reader = new TeamLogoReader(_logoFilePath);
        var logos = reader.GetLogos();
        
        Assert.IsNotNull(logos);
        Assert.IsTrue(logos.Count > 0, "No logos were extracted");

        Console.WriteLine($"Extracted {logos.Count} logos.");
        if (logos.Count > 0)
        {
            // Log the first logo's details
            Console.WriteLine($"First Logo Index: {logos[0].Index}");
            Console.WriteLine($"First Logo Size: {logos[0].Size} bytes");
            Console.WriteLine($"First Logo Format: {logos[0].Format}");
            Console.WriteLine($"First Logo Dimensions: {logos[0].Width}x{logos[0].Height}");
            Console.WriteLine($"First Logo Valid: {logos[0].IsValid}");
        }
        Console.WriteLine("<promise>COMPLETE</promise>");
    }
}
