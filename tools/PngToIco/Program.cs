// Builds a valid .ico file by wrapping the PNG in an ICO container (Windows supports PNG inside ICO).

if (args.Length < 2)
{
    Console.WriteLine("Usage: PngToIco <input.png> <output.ico>");
    return 1;
}

string pngPath = args[0];
string icoPath = args[1];

if (!File.Exists(pngPath))
{
    Console.WriteLine($"Not found: {pngPath}");
    return 1;
}

byte[] png = File.ReadAllBytes(pngPath);
// ICO header: 2 reserved, 2 type (1=ICO), 2 number of images
// Entry: 1 width, 1 height, 1 color count, 1 reserved, 2 planes, 2 bpp, 4 size, 4 offset
const int headerSize = 6;
const int entrySize = 16;
int offset = headerSize + entrySize;

using var ms = new MemoryStream();
using var w = new BinaryWriter(ms);

// ICONDIR
w.Write((ushort)0);
w.Write((ushort)1);
w.Write((ushort)1);

// ICONDIRENTRY: 0,0 = 256x256; 0 colors; 0 reserved; 1 plane; 32 bpp; size; offset
w.Write((byte)0);   // width (0 = 256)
w.Write((byte)0);   // height (0 = 256)
w.Write((byte)0);   // color count
w.Write((byte)0);   // reserved
w.Write((ushort)1); // color planes
w.Write((ushort)32);// bits per pixel
w.Write((uint)png.Length);
w.Write((uint)offset);

w.Flush();
byte[] headerAndEntry = ms.ToArray();
if (headerAndEntry.Length != offset)
    return 1;

using var outStream = File.Create(icoPath);
outStream.Write(headerAndEntry, 0, offset);
outStream.Write(png, 0, png.Length);
outStream.Close();

Console.WriteLine($"Written: {icoPath} ({offset + png.Length} bytes)");
return 0;
