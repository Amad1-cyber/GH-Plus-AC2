"""Read-only disassembly of the installed 2002 client for protocol layout research."""
import sys
import struct
import re
import pefile
from capstone import Cs, CS_ARCH_X86, CS_MODE_32

pe = pefile.PE(sys.argv[1])
memory = pe.get_memory_mapped_image()
base = pe.OPTIONAL_HEADER.ImageBase
if sys.argv[2] == "strings":
    for match in re.finditer(rb"[\x20-\x7e]{5,}", memory):
        if sys.argv[3].lower() in match[0].decode("ascii").lower():
            print(f"{base + match.start():08X} {match[0].decode('ascii')}")
    sys.exit()
if sys.argv[2] == "value":
    needle = struct.pack("<I", int(sys.argv[3], 16))
    for match in re.finditer(re.escape(needle), memory):
        address = base + match.start()
        print(f"{address:08X} bytes={memory[max(0, match.start()-12):match.start()+20].hex()}")
    sys.exit()
if sys.argv[2] == "vtable":
    table = int(sys.argv[3], 16)
    start = struct.unpack_from("<I", memory, table - base + 0x14)[0]
    size = 1400
elif sys.argv[2] == "native":
    kind = int(sys.argv[3], 16)
    slot = memory[0x44D80C - base + kind - 0x82]
    start = struct.unpack_from("<I", memory, 0x44D7A0 - base + slot * 4)[0]
    size = 32
else:
    start = int(sys.argv[2], 16)
    size = int(sys.argv[3], 0) if len(sys.argv) > 3 else 512
for ins in Cs(CS_ARCH_X86, CS_MODE_32).disasm(memory[start - base:start - base + size], start):
    print(f"{ins.address:08X} {ins.mnemonic:8} {ins.op_str}")
