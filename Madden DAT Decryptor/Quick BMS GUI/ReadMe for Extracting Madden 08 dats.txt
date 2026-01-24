1. Extract Quick BMS GUI folder to the root of the C drive.

2. Start Quick BMS Editor GUI.exe from within the Quick BMS GUI folder.

3. Select Script File by clicking Open on the Script File Menu button and naviagating to C:\Quick BMS GUI\Scripts  Select the only script in the script folder, which is "madden_terf.bms"

4. Select Archive File by clicking Open Archive on the Archive File Menu button and navigating to a Madden dat file you wish to unpack/uncompress

5. Select Output Folder by clicking Select Output Folder on the Folders Menu button and navigating to or creating a new folder where you would like the unpacked/uncompressed dat files to be placed.

6. Click Extract and wait a few seconds depending on size of dat file.


* The first file extracted will output as File0.  The -N option should already be listed in the Option 1 field.  This option causes the output file numbers to be numbered in decimal and not hex.

** One thing to remember; Madden dat files sometimes contain more dat files, which then contain compressed files.  For example, UIS_GRP_ALL.DAT contains 30 uncompressed dat files.  However, each one of those 30 files contain many compressed files.

*** The credit for the Madden decompression process goes completely to ALUIGI at Zenhax.com who is the author of Quick BMS and the madden_terf.bms script.