using AC2RE.Definitions;
var game = args[0];
using var portal = new DatReader(Path.Combine(game, "portal.dat"));
using var reader = portal.getFileReader(new DataId(0x56000005));
var lib = new WLib(reader, SectionType.Opcode, SectionType.StringLitTable, SectionType.VTable);
var vt = lib.byteStream.vTable; var code = lib.byteStream.opcodeStream.opcodeBytes; var strings = lib.byteStream.stringLitTable?.strings;
var nameOf = vt.packageNameToType.GroupBy(p => (uint)p.Value).ToDictionary(g => g.Key, g => string.Join("/", g.Select(p => p.Key)));
string Name(uint package) => nameOf.TryGetValue(package, out var n) ? n : $"pkg{package:X}";
if (args.Length > 1 && args[1] == "names") { foreach (var kv in vt.packageNameToType.Where(p => p.Key.Contains(args[2], StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"{kv.Key} = 0x{(uint)kv.Value:X}"); return; }
var starts = vt.vTable.SelectMany(t => t).Where(o => o > 0 && o < code.Length).Distinct().OrderBy(o => o).ToArray();
foreach (var arg in args.Skip(1))
{
    var id = Convert.ToUInt32(arg, 16);
    var package = (int)((id >> 16) & 0x7FFF); var func = (int)(id & 0xFFFF);
    if (package >= vt.funcMapper.Count || func >= vt.funcMapper[package].Count) { Console.WriteLine($"== 0x{id:X8}: no such function (package 0x{package:X} has {(package < vt.funcMapper.Count ? vt.funcMapper[package].Count : 0)})"); continue; }
    var loc = vt.funcMapper[package][func];
    if (loc.packageNum >= vt.vTable.Count || loc.funcNum >= vt.vTable[loc.packageNum].Count)
    { Console.WriteLine($"== 0x{id:X8}: no bytecode body"); continue; }
    var offset = vt.vTable[loc.packageNum][loc.funcNum];
    var end = starts.FirstOrDefault(o => o > offset); if (end == 0) end = (uint)code.Length;
    Console.WriteLine($"== 0x{id:X8}: package 0x{package:X} {Name((uint)package)} function 0x{func:X} -> vtable {loc.packageNum:X}:{loc.funcNum:X} @0x{offset:X} ({(end - offset) / 4} words)");
    for (var i = (int)offset; i < end && i + 4 <= code.Length; i += 4)
    {
        var raw = BitConverter.ToUInt32(code, i);
        var op = (Opcode)(raw & 0x7F); var dword = (raw & 0x80) != 0; var tag = (StackType)(byte)((raw & 0x0F00) >> 8); var imm = (short)(raw >> 16);
        var text = $"  {i:X6} {raw:X8} {op}{(dword ? "(L)" : "")} imm={imm} tag={tag}";
        switch (op)
        {
            case Opcode.PUSH: i += 4; text += $" value=0x{BitConverter.ToUInt32(code, i):X8}"; if (dword) { i += 4; text += $"/{BitConverter.ToUInt32(code, i):X8}"; } break;
            case Opcode.NEW: case Opcode.NEW_NATIVE: i += 4; var pt = BitConverter.ToUInt32(code, i); text += $" package=0x{pt:X} {Name(pt)}"; break;
            case Opcode.NEW_STRING: i += 4; var si = BitConverter.ToInt32(code, i); text += $" \"{(strings is not null && si >= 0 && si < strings.Count ? strings[si] : "?")}\""; break;
            case Opcode.CALL: case Opcode.CALL_EFUN: i += 4; var f = BitConverter.ToUInt32(code, i); text += $" -> 0x{f:X8} ({Name((f >> 16) & 0x7FFF)} fn 0x{f & 0xFFFF:X})"; break;
            case Opcode.OPTIMIZED_THIS_CALL: case Opcode.OPTIMIZED_THIS_CALLEFUN: case Opcode.OPTIMIZED_LOAD_CALL: case Opcode.OPTIMIZED_LOAD_CALLEFUN:
            case Opcode.OPTIMIZED_RLOAD_CALL: case Opcode.OPTIMIZED_RLOAD_CALLEFUN: case Opcode.OPTIMIZED_THIS_RLOAD: case Opcode.CALLSTATIC:
                i += 4; var g = BitConverter.ToUInt32(code, i); text += $" -> 0x{g:X8} ({Name((g >> 16) & 0x7FFF)} fn 0x{g & 0xFFFF:X})"; break;
            case Opcode.SWITCH: i += 4; i += 4; var cases = BitConverter.ToUInt32(code, i); i += (int)cases * 8; text += $" cases={cases}"; break;
        }
        Console.WriteLine(text);
        if (op == Opcode.DEAD_CODE) break;
    }
}
