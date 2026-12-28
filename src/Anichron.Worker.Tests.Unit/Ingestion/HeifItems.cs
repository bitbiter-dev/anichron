using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion;

/// <summary>Writes HEIFs whose items lie one after another at the end of the file.</summary>
internal static class HeifItems
{
    internal sealed record Item(string Type, byte[] Data)
    {
        /// <summary>The item's id; its place in the list, from 1, when null.</summary>
        public int? Id { get; init; }

        /// <summary>The extents its data is split over; all but the first are empty.</summary>
        public int Pieces { get; init; } = 1;

        /// <summary>Where its offset counts from: 0 for the file.</summary>
        public int Construction { get; init; }
    }

    /// <summary>A HEIF of some items.</summary>
    /// <param name="items">The items, in the order of their data.</param>
    /// <param name="version">The version of the <c>iloc</c> box.</param>
    /// <param name="baseSize">The bytes of an item's base offset.</param>
    /// <param name="indexSize">The bytes of an extent's index.</param>
    /// <param name="entryVersion">The version of the <c>infe</c> boxes.</param>
    /// <param name="listedBackwards">Whether the last item is listed first.</param>
    /// <param name="size">The size of the primary item, when it has one.</param>
    /// <param name="sizes">The sizes the <c>iloc</c> box declares, when they are not the ones it uses.</param>
    /// <param name="place">Gives every item's offset and length from the file's length, when they are not the right ones.</param>
    /// <param name="listings">How often each item is listed.</param>
    /// <param name="locations">How often each item's place is listed.</param>
    public static byte[] File(
        Item[] items, byte version = 0, int baseSize = 0, int indexSize = 0, byte entryVersion = 2, bool listedBackwards = false,
        (uint Width, uint Height)? size = null, int? sizes = null, Func<uint, (uint Offset, uint Length)>? place = null,
        int listings = 1, int locations = 1)
    {
        var head = Head(0);
        return [.. Head((uint)head.Length), .. items.SelectMany(item => item.Data)];

        byte[] Head(uint dataStart)
        {
            var end = dataStart + (uint)items.Sum(item => item.Data.Length);
            List<byte[]> types = [];
            List<byte[]> places = [];
            var at = dataStart;
            var isOld = version == 0;
            var isLong = version == 2;
            var hasLongIds = entryVersion == 3;
            for (var index = 0; index < items.Length; index++)
            {
                var item = items[index];
                var id = item.Id ?? (index + 1);
                var (offset, length) = place?.Invoke(end) ?? (at, (uint)item.Data.Length);
                types.Add(FullBox("infe", entryVersion, 0, ItemId(id, hasLongIds), UInt16(0), Encoding.ASCII.GetBytes(item.Type), [0]));
                places.Add([.. ItemId(id, isLong), .. isOld ? [] : UInt16(item.Construction), .. UInt16(0), .. Place(offset, length, item.Pieces)]);
                at += (uint)item.Data.Length;
            }

            types = [.. Enumerable.Repeat(types, listings).SelectMany(list => list)];
            places = [.. Enumerable.Repeat(places, locations).SelectMany(list => list)];
            if (listedBackwards)
                places.Reverse();
            return
            [
                .. Box("ftyp", "heic"u8.ToArray(), new byte[4], "mif1heic"u8.ToArray()),
                .. FullBox("meta", 0, 0,
                    FullBox("pitm", 0, 0, UInt16(items.Length + 1)),
                    FullBox("iinf", isOld ? (byte)0 : (byte)1, 0, isOld ? UInt16(types.Count) : UInt32((uint)types.Count), Joined(types)),
                    FullBox("iloc", version, 0, UInt16(sizes ?? (0x4400 + (baseSize * 16) + indexSize)), ItemId(places.Count, isLong), Joined(places)),
                    size is { } primary ? Properties(primary.Width, primary.Height) : []),
            ];
        }

        byte[] Place(uint offset, uint length, int pieces)
        {
            var isBased = baseSize > 0;
            byte[] start = [.. new byte[Math.Max(baseSize - 4, 0)], .. isBased ? UInt32(offset - 1) : []];
            byte[] first = [.. new byte[indexSize], .. UInt32(isBased ? 1 : offset), .. UInt32(length)];
            return [.. start, .. UInt16(pieces), .. first, .. Enumerable.Repeat((byte)0, (pieces - 1) * first.Length)];
        }

        byte[] Properties(uint width, uint height)
            => Box("iprp", Box("ipco", FullBox("ispe", 0, 0, UInt32(width), UInt32(height))), FullBox("ipma", 0, 0, UInt32(1), UInt16(items.Length + 1), [1, 1]));
    }

    private static byte[] ItemId(int id, bool isLongId) => isLongId ? UInt32((uint)id) : UInt16(id);

    private static byte[] Joined(IEnumerable<byte[]> parts) => [.. parts.SelectMany(part => part)];
}
