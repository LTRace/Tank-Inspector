using System;
using System.Collections.Generic;
using System.Text;

namespace Smellyriver.TankInspector.Graphics
{
    /// <summary>
    /// Minimal reader for Havok binary tagfiles ("TAG0", SDK 2015 and later, including the compact 2019+
    /// revision used by World of Tanks' collision_client/*.havok files).
    /// In the compact revision every pointer, array, relative pointer and string field is stored as a 32-bit
    /// index into the ITEM table, and record layouts (member offsets/sizes) come from the TYPE section.
    /// Values are decoded generically: records become dictionaries, references become <see cref="Ref"/>.
    /// </summary>
    internal sealed class HavokTagfile
    {
        public sealed class Ref
        {
            public readonly int Index;
            public Ref(int index) { this.Index = index; }
        }

        private sealed class TypeInfo
        {
            public string Name;
            public List<KeyValuePair<string, int>> Template = new List<KeyValuePair<string, int>>();
            public int Parent;
            public int Format;
            public int SubType;
            public int Size;
            public readonly List<Member> Members = new List<Member>();
        }

        private struct Member
        {
            public string Name;
            public int Offset;
            public int Type;
        }

        private struct Item
        {
            public int Type;
            public int Offset;
            public int Count;
        }

        private readonly byte[] _data;
        private readonly int _dataStart;
        private readonly List<TypeInfo> _types = new List<TypeInfo> { null };
        private readonly List<Item> _items = new List<Item>();

        public int ItemCount => _items.Count;

        public HavokTagfile(byte[] data)
        {
            _data = data;
            var sections = new Dictionary<string, KeyValuePair<int, int>>();
            this.ReadSections(0, data.Length, sections);

            if (!sections.TryGetValue("DATA", out KeyValuePair<int, int> dataSection))
                throw new InvalidOperationException("not a Havok tagfile (no DATA section)");
            _dataStart = dataSection.Key;

            var typeStrings = this.ReadStrings(Section(sections, "TSTR", "TST1"));
            var fieldStrings = this.ReadStrings(Section(sections, "FSTR", "FST1"));
            this.ReadTypeNames(Section(sections, "TNAM", "TNA1"), typeStrings);
            this.ReadTypeBodies(Section(sections, "TBOD", "TBDY"), fieldStrings);

            var items = Section(sections, "ITEM", "ITEM");
            for (var offset = items.Key; offset + 12 <= items.Value; offset += 12)
            {
                var typeAndFlags = BitConverter.ToUInt32(data, offset);
                _items.Add(new Item
                {
                    Type = (int)(typeAndFlags & 0xFFFFFF),
                    Offset = BitConverter.ToInt32(data, offset + 4),
                    Count = BitConverter.ToInt32(data, offset + 8)
                });
            }
        }

        private static KeyValuePair<int, int> Section(Dictionary<string, KeyValuePair<int, int>> sections, string name, string alternative)
        {
            if (sections.TryGetValue(name, out KeyValuePair<int, int> range) || sections.TryGetValue(alternative, out range))
                return range;
            throw new InvalidOperationException($"Havok tagfile has no {name} section");
        }

        private void ReadSections(int offset, int end, Dictionary<string, KeyValuePair<int, int>> sections)
        {
            while (offset + 8 <= end)
            {
                var header = (uint)(_data[offset] << 24 | _data[offset + 1] << 16 | _data[offset + 2] << 8 | _data[offset + 3]);
                var size = (int)(header & 0x3FFFFFFF);
                var isLeaf = (header & 0x40000000) != 0;
                if (size < 8)
                    break;
                var tag = Encoding.ASCII.GetString(_data, offset + 4, 4);
                if (!sections.ContainsKey(tag))
                    sections[tag] = new KeyValuePair<int, int>(offset + 8, offset + size);
                if (!isLeaf)
                    this.ReadSections(offset + 8, offset + size, sections);
                offset += size;
            }
        }

        private List<string> ReadStrings(KeyValuePair<int, int> range)
        {
            var result = new List<string>();
            var start = range.Key;
            for (var i = range.Key; i < range.Value; ++i)
            {
                if (_data[i] == 0)
                {
                    result.Add(Encoding.ASCII.GetString(_data, start, i - start));
                    start = i + 1;
                }
            }
            return result;
        }

        private int ReadVarInt(ref int offset)
        {
            int b = _data[offset++];
            if ((b & 0x80) == 0) return b;
            if ((b & 0xC0) == 0x80) return ((b & 0x3F) << 8) | _data[offset++];
            if ((b & 0xE0) == 0xC0)
            {
                var v = ((b & 0x1F) << 16) | (_data[offset] << 8) | _data[offset + 1];
                offset += 2;
                return v;
            }
            if ((b & 0xF8) == 0xE0)
            {
                var v = ((b & 0x07) << 24) | (_data[offset] << 16) | (_data[offset + 1] << 8) | _data[offset + 2];
                offset += 3;
                return v;
            }
            if ((b & 0xF8) == 0xE8)
            {
                // 5-byte form: only the low 32 bits are meaningful for anything we read
                var v = (_data[offset] << 24) | (_data[offset + 1] << 16) | (_data[offset + 2] << 8) | _data[offset + 3];
                offset += 4;
                return v;
            }
            throw new InvalidOperationException($"bad varint 0x{b:x2} in Havok type data");
        }

        private void ReadTypeNames(KeyValuePair<int, int> range, List<string> strings)
        {
            var offset = range.Key;
            var count = this.ReadVarInt(ref offset);
            for (var i = 1; i < count; ++i)
            {
                var type = new TypeInfo { Name = strings[this.ReadVarInt(ref offset)] };
                var templateCount = this.ReadVarInt(ref offset);
                for (var t = 0; t < templateCount; ++t)
                {
                    var name = strings[this.ReadVarInt(ref offset)];
                    type.Template.Add(new KeyValuePair<string, int>(name, this.ReadVarInt(ref offset)));
                }
                _types.Add(type);
            }
        }

        private void ReadTypeBodies(KeyValuePair<int, int> range, List<string> fieldStrings)
        {
            var offset = range.Key;
            while (offset < range.Value)
            {
                var typeIndex = this.ReadVarInt(ref offset);
                if (typeIndex == 0)
                    continue;
                var type = _types[typeIndex];
                type.Parent = this.ReadVarInt(ref offset);
                var flags = this.ReadVarInt(ref offset);
                if ((flags & 1) != 0) type.Format = this.ReadVarInt(ref offset);
                if ((flags & 2) != 0) type.SubType = this.ReadVarInt(ref offset);
                if ((flags & 4) != 0) this.ReadVarInt(ref offset);                        // version
                if ((flags & 8) != 0) { type.Size = this.ReadVarInt(ref offset); this.ReadVarInt(ref offset); }  // size, alignment
                if ((flags & 16) != 0) this.ReadVarInt(ref offset);                       // abstract value
                if ((flags & 32) != 0)
                {
                    // the high bits of the member count carry other information in the 2019+ revision
                    var memberCount = this.ReadVarInt(ref offset) & 0xFFFF;
                    for (var m = 0; m < memberCount; ++m)
                    {
                        var name = fieldStrings[this.ReadVarInt(ref offset)];
                        this.ReadVarInt(ref offset);                                       // member flags
                        var memberOffset = this.ReadVarInt(ref offset);
                        var memberType = this.ReadVarInt(ref offset);
                        type.Members.Add(new Member { Name = name, Offset = memberOffset, Type = memberType });
                    }
                }
                if ((flags & 64) != 0)
                {
                    var interfaceCount = this.ReadVarInt(ref offset);
                    for (var i = 0; i < interfaceCount; ++i) { this.ReadVarInt(ref offset); this.ReadVarInt(ref offset); }
                }
                if ((flags & 128) != 0) this.ReadVarInt(ref offset);                      // attribute
            }
        }

        public string TypeName(int typeIndex) => typeIndex > 0 && typeIndex < _types.Count ? _types[typeIndex].Name : null;

        public string ItemTypeName(int itemIndex) => this.TypeName(_items[itemIndex].Type);

        private int ResolveFormat(int typeIndex)
        {
            var type = _types[typeIndex];
            while (type.Format == 0 && type.Parent != 0)
            {
                typeIndex = type.Parent;
                type = _types[typeIndex];
            }
            return typeIndex;
        }

        private int SizeOf(int typeIndex)
        {
            var type = _types[typeIndex];
            while (type.Size == 0 && type.Parent != 0)
                type = _types[type.Parent];
            return type.Size;
        }

        private IEnumerable<Member> AllMembers(int typeIndex)
        {
            var chain = new List<int>();
            while (typeIndex != 0)
            {
                chain.Add(typeIndex);
                typeIndex = _types[typeIndex].Parent;
            }
            for (var i = chain.Count - 1; i >= 0; --i)
                foreach (var member in _types[chain[i]].Members)
                    yield return member;
        }

        private object Read(int typeIndex, int offset)
        {
            var resolved = this.ResolveFormat(typeIndex);
            var type = _types[resolved];
            var format = type.Format;
            var position = _dataStart + offset;
            switch (format & 0x1F)
            {
                case 7: // record
                    var record = new Dictionary<string, object>();
                    foreach (var member in this.AllMembers(typeIndex))
                        record[member.Name] = this.Read(member.Type, offset + member.Offset);
                    return record;

                case 8 when (format & 0x20) != 0: // fixed-size tuple, e.g. hkVector4 = float[4]
                    var count = format >> 8;
                    var elementSize = this.SizeOf(type.SubType);
                    var tuple = new object[count];
                    for (var i = 0; i < count; ++i)
                        tuple[i] = this.Read(type.SubType, offset + i * elementSize);
                    return tuple;

                case 3: // string: item index of a char array
                    var stringItem = BitConverter.ToInt32(_data, position);
                    if (stringItem <= 0 || stringItem >= _items.Count)
                        return null;
                    var item = _items[stringItem];
                    var start = _dataStart + item.Offset;
                    var end = start;
                    while (end < start + item.Count && _data[end] != 0) ++end;
                    return Encoding.ASCII.GetString(_data, start, end - start);

                case 6: // pointer
                case 8: // array
                    return new Ref(BitConverter.ToInt32(_data, position));

                case 4: // integer
                    var size = (format & 0x2000) != 0 ? 1 : (format & 0x4000) != 0 ? 2 : (format & 0x8000) != 0 ? 4 : (format & 0x10000) != 0 ? 8 : this.SizeOf(resolved);
                    var signed = (format & 0x200) != 0;
                    switch (size)
                    {
                        case 1: return signed ? (long)(sbyte)_data[position] : _data[position];
                        case 2: return signed ? (long)BitConverter.ToInt16(_data, position) : BitConverter.ToUInt16(_data, position);
                        case 4: return signed ? (long)BitConverter.ToInt32(_data, position) : BitConverter.ToUInt32(_data, position);
                        default: return signed ? BitConverter.ToInt64(_data, position) : (long)BitConverter.ToUInt64(_data, position);
                    }

                case 5: // float
                    var floatSize = this.SizeOf(resolved);
                    if (floatSize == 8) return BitConverter.ToDouble(_data, position);
                    if (floatSize == 2) return (double)HalfToSingle(BitConverter.ToUInt16(_data, position));
                    return (double)BitConverter.ToSingle(_data, position);

                case 2: // bool
                    return _data[position] != 0;

                default:
                    return null;
            }
        }

        private static float HalfToSingle(ushort h)
        {
            var sign = (h >> 15) & 1;
            var exponent = (h >> 10) & 0x1F;
            var mantissa = h & 0x3FF;
            float value;
            if (exponent == 0) value = (float)(mantissa * Math.Pow(2, -24));
            else if (exponent == 31) value = mantissa == 0 ? float.PositiveInfinity : float.NaN;
            else value = (float)((1 + mantissa / 1024.0) * Math.Pow(2, exponent - 15));
            return sign == 1 ? -value : value;
        }

        /// <summary>Decodes every element of an item (null for the empty item 0).</summary>
        public List<object> ReadItem(int itemIndex)
        {
            if (itemIndex <= 0 || itemIndex >= _items.Count)
                return null;
            var item = _items[itemIndex];
            if (item.Type == 0)
                return null;
            var elementSize = this.SizeOf(item.Type);
            var result = new List<object>(item.Count);
            for (var i = 0; i < item.Count; ++i)
                result.Add(this.Read(item.Type, item.Offset + i * elementSize));
            return result;
        }

        public List<object> Deref(object reference) => reference is Ref r ? this.ReadItem(r.Index) : null;

        public Dictionary<string, object> DerefSingle(object reference)
        {
            var list = this.Deref(reference);
            return list != null && list.Count > 0 ? list[0] as Dictionary<string, object> : null;
        }
    }
}
