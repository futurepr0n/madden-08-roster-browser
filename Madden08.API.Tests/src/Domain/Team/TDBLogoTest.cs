using Madden08.API.TDB;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace Madden08.API.Tests.Domain.Team;

[TestClass]
public class TDBLogoTest
{
    private string _logoFilePath = "";
    private string _dllPath = "";

    [TestInitialize]
    public void Setup()
    {
        // Try to find the file
        var path = @"C:\Users\Mark\Development\madden-08-roster-browser\UIS_LIB_TEAM_LOGOS.dat";
        if (File.Exists(path))
        {
            _logoFilePath = path;
        }
        else
        {
            Assert.Inconclusive("UIS_LIB_TEAM_LOGOS.dat not found at default location.");
        }

        // TDBAccess relies on tdbaccess.dll being in the same dir or PATH.
        // It should be copied by the build, but let's double check.
        _dllPath = Path.Combine(AppContext.BaseDirectory, "tdbaccess.dll");
        if (!File.Exists(_dllPath))
        {
             Console.WriteLine($"WARNING: tdbaccess.dll not found at {_dllPath}");
        }
    }

    [TestMethod]
    public void CanOpenAsTDB()
    {
        Console.WriteLine($"Attempting to open {_logoFilePath} as TDB...");
        
        // TDBOpen returns an integer handle. 
        // Based on typical TDB behavior, > 0 is success, 0 or -1 is error.
        // Wait, TDBAccess is internal in Madden08.API.
        // We need to use reflection or copy the wrapper locally for this test 
        // if InternalsVisibleTo isn't set.
        // Let's assume for a moment we can access it; if not, build will fail and I'll fix it.
        
        // ACTUALLY: I should just copy the P/Invoke here to avoid access issues 
        // and avoid modifying the main project just for this probe.
        
        int handle = TDBWrapper.TDBOpen(_logoFilePath);
        Console.WriteLine($"TDBOpen returned handle: {handle}");
        
        if (handle > 0)
        {
            int tableCount = TDBWrapper.TDBDatabaseGetTableCount(handle);
            Console.WriteLine($"Table Count: {tableCount}");
            
            TDBWrapper.TDBClose(handle);
            
            if (tableCount > 0)
            {
                Console.WriteLine("SUCCESS: File opened as TDB and has tables.");
                Console.WriteLine("<promise>TDB_CONFIRMED</promise>");
            }
            else
            {
                 Console.WriteLine("opened as TDB but has 0 tables?");
            }
        }
        else
        {
            Console.WriteLine("FAILED: TDBOpen returned invalid handle.");
            Console.WriteLine("<promise>TDB_FAILED</promise>");
        }
    }

    // Local wrapper to avoid internal access issues
    private static class TDBWrapper
    {
        [System.Runtime.InteropServices.DllImport("tdbaccess.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        public static extern int TDBOpen(string fileName);

        [System.Runtime.InteropServices.DllImport("tdbaccess.dll", SetLastError = true)]
        public static extern bool TDBClose(int handle);
        
        [System.Runtime.InteropServices.DllImport("tdbaccess.dll", SetLastError = true)]
        public static extern int TDBDatabaseGetTableCount(int handle);
    }
}
