Place your own BBC Model B ROM images in this directory:

OS12.ROM    Acorn MOS 1.20 (16384 bytes)
BASIC2.ROM  BBC BASIC II (16384 bytes)
DFS.ROM     Acorn DFS for the Intel 8271 controller (8192 or 16384 bytes)

Use an original Model B 8271-compatible DFS ROM, not a 1770/ADFS ROM.
An 8 KiB DFS image is mirrored to fill its 16 KiB sideways ROM bank.
BASIC is in slot 15, DFS in slot 14.

The project copies ROM files to its output ROMs folder at build time.
The emulator loads these filenames automatically at startup.
Manual ROM selection is available in the File menu.
No Acorn ROM images are distributed with this project.
