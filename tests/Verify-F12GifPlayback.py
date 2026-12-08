"""Emulate F1.2 GIF playback of the first trial payload with the signed package as data.

Checks the boot-time frame-0 offset, the frame table loader, the RLE decoder and the pixels
sent to the LCD for each bank-1 frame count given. No device is opened.
"""

import argparse
from collections import Counter
from hashlib import sha256
from pathlib import Path
import struct

from unicorn import Uc, UC_ARCH_ARM, UC_HOOK_CODE, UC_HOOK_MEM_WRITE, UC_MODE_MCLASS, UC_MODE_THUMB
from unicorn import arm_const as registers

PACKAGE_SHA256 = "7B08371C48FB7B5FDFD3ED17677720E0C5EF3561E1FF4D7002B276E70F5D0F41"
GIF_BANK_2 = 0x01000000
FRAME0_START = 0x20000487  # Written once at boot by 0x658C.
TEAL, AMBER = 0x0312, 0x9200
RED, GREEN, BLUE = 0xF800, 0x07E0, 0x001F

# The 38-byte payload from diagnostics/Prepare-GifTrial.ps1, as sent in one zero-padded page.
PAYLOAD = bytes([
    0x02, 0x00,
    0x1D, 0, 0, 0, 0x40, 0x01, 0xAA, 0x00, 0x03, 0x00,
    0x25, 0, 0, 0, 0x40, 0x01, 0xAA, 0x00, 0x03, 0x00,
    0xFF, 0xFF, 0x12, 0x03, 0x81, 0xD4, 0x12, 0x03,
    0xFF, 0xFF, 0x00, 0x92, 0x81, 0xD4, 0x00, 0x92,
])

# The 56-byte payload from diagnostics/Prepare-GifBank1Trial.ps1 for the planned bank-1 trial.
BANK1_PAYLOAD = bytes.fromhex(
    "03 00 27 00 00 00 40 01 aa 00 03 00 2f 00 00 00 40 01 aa 00 03 00 37 00 00 00 40 01 aa 00 03 00"
    " ff ff 00 f8 81 d4 00 f8 ff ff e0 07 81 d4 e0 07 ff ff 1f 00 81 d4 1f 00"
)

# Helpers outside the decode path: SPI chip select, DMA wait, widget overlay, LCD RAM-write, delay.
STUBS = {0xAEFC, 0xB0E4, 0xB394, 0x2B88, 0x9B44, 0xC30E}


class Panel:
    def __init__(self, image, bank1_frames, selector=2, bank1=None):
        bank2 = PAYLOAD.ljust(256, b"\0").ljust(4096, b"\xff")
        if bank1 is None:
            bank1 = struct.pack("<H", bank1_frames).ljust(4096, b"\xee")
        self.flash = {0: bank1, GIF_BANK_2: bank2}
        self.lcd = []
        self.reads = []
        cpu = self.cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB | UC_MODE_MCLASS)
        cpu.mem_map(0, 0x10000)
        cpu.mem_write(0x1000, image)
        cpu.mem_map(0x20000000, 0x10000)
        cpu.mem_map(0x40000000, 0x100000)
        cpu.mem_map(0x60000000, 0x10000)
        cpu.mem_map(0xE0000000, 0x100000)
        # Value required by the RLE decoder's gate at 0xC3B0; the physical register is unread.
        cpu.mem_write(0x40080180, struct.pack("<I", 0x0376 << 16))
        cpu.mem_write(0x20000029, bytes([selector]))  # 02 after trial 1's finish
        cpu.mem_write(0x2000001F, b"\x06")
        cpu.mem_write(0x20000026, b"\x06")
        cpu.hook_add(UC_HOOK_MEM_WRITE, self.on_lcd, begin=0x60000000, end=0x6000FFFF)
        cpu.hook_add(UC_HOOK_CODE, self.on_code)
        self.image = image

    def read_flash(self, address, length):
        for base, data in self.flash.items():
            if base <= address < base + len(data):
                return data[address - base:address - base + length].ljust(length, b"\xff")
        return b"\xff" * length

    def on_lcd(self, cpu, access, address, size, value, data):
        self.lcd.append((address == 0x60000000, value & 0xFF))

    def on_code(self, cpu, address, size, data):
        r0, r1, r2 = (cpu.reg_read(r) for r in (
            registers.UC_ARM_REG_R0, registers.UC_ARM_REG_R1, registers.UC_ARM_REG_R2))
        if address == 0xAF9C:  # Byte-wise SPI read: destination, address, length.
            self.reads.append((r1, r2))
            cpu.mem_write(r0, self.read_flash(r1, r2))
        elif address == 0xB194:  # Bulk read: address, destination, length.
            self.reads.append((r0, r2))
            cpu.mem_write(r1, self.read_flash(r0, r2))
        elif address not in STUBS:
            return
        cpu.reg_write(registers.UC_ARM_REG_PC, cpu.reg_read(registers.UC_ARM_REG_LR))

    def call(self, function, count=50_000_000):
        cpu = self.cpu
        cpu.reg_write(registers.UC_ARM_REG_SP, 0x2000F000)
        cpu.reg_write(registers.UC_ARM_REG_LR, 0x1001)
        cpu.mem_write(0x1000, b"\xfe\xe7")
        try:
            cpu.emu_start(function | 1, 0x1000, count=count)
        finally:
            cpu.mem_write(0x1000, self.image[:2])

    def tick(self, count=50_000_000):
        """Run one GIF-mode playback tick at 0x92C8 and return the pixels sent to the LCD."""
        self.lcd.clear()
        self.reads.clear()
        self.cpu.mem_write(0x20000072, b"\xff\xff")  # Frame delay elapsed.
        self.call(0x92C8, count)
        pixels, raw, skip, active = [], [], 0, False
        for command, value in self.lcd:
            if command:
                active, skip, raw = value in (0x2A, 0x2C), 4 if value == 0x2A else 0, []
            elif active and skip:
                skip -= 1
            elif active:
                raw.append(value)
        pixels = [raw[i] << 8 | raw[i + 1] for i in range(0, len(raw) - 1, 2)]
        return pixels


def play(image, bank1_frames, ticks=2, count=50_000_000):
    panel = Panel(image, bank1_frames)
    panel.call(0x658C)
    start = struct.unpack("<I", panel.cpu.mem_read(FRAME0_START, 4))[0]
    first = panel.tick(count)
    first_reads = list(panel.reads)
    second = panel.tick(count) if ticks > 1 else None
    return start, first, first_reads, second


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Official Gv_lcd_fw_update_N50_ICE_F1.2.exe")
    args = parser.parse_args()
    package = args.package.read_bytes()
    if sha256(package).hexdigest().upper() != PACKAGE_SHA256:
        parser.error("This verification requires the documented F1.2 package hash.")
    image = package[19_932:19_932 + 56_404]

    # Bank 1 holding a two-frame animation: offsets line up and both colours decode.
    start, first, reads, second = play(image, 2)
    assert start == 22
    assert (GIF_BANK_2 + 2, 20) in reads and (GIF_BANK_2 + 22, 8) in reads
    assert Counter(first) == Counter({TEAL: 54_400})
    assert Counter(second) == Counter({AMBER: 54_400})

    # Any other bank-1 count moves frame 0 of bank 2 off its data; frame-table reads are unchanged.
    # A misplaced frame can decode millions of pixels, so stop shortly after its first data read.
    for frames, expected_start in ((1, 12), (3, 32), (5, 52), (20, 202)):
        start, _, reads, _ = play(image, frames, ticks=1, count=200_000)
        assert start == expected_start
        assert reads[0] == (GIF_BANK_2 + 2, 20)
        assert reads[1][0] == GIF_BANK_2 + expected_start

    # Bank-1 payload after a panel restart: the boot offset comes from the new bank-1 table.
    # E5 (0x7F66), F2 finish (0x893E) and the wrap at 0x9322 all set the frame counter to 1,
    # so after selecting GIF mode only frames 1..n-1 play. Frame 0 decodes correctly if reached.
    page = BANK1_PAYLOAD.ljust(256, b"\0").ljust(4096, b"\xff")
    panel = Panel(image, 3, selector=1, bank1=page)
    panel.call(0x658C)
    assert struct.unpack("<I", panel.cpu.mem_read(FRAME0_START, 4))[0] == 32
    panel.cpu.mem_write(0x20000074, struct.pack("<H", 3))  # Frame count restored from the saved header.
    first = Counter(panel.tick())  # Counter at 0, reached only through the timed path at 0x18A0.
    assert first == Counter({RED: 54_400}), first
    panel.cpu.mem_write(0x20000021, b"\x01")  # As E5 06 leaves it.
    shown = []
    for _ in range(4):
        pixels = Counter(panel.tick())
        assert len(pixels) == 1 and sum(pixels.values()) == 54_400
        shown.append(next(iter(pixels)))
    assert shown == [GREEN, BLUE, GREEN, BLUE], shown

    print("Verified bank-2 GIF frame 0 depends on bank 1's frame count; the trial payload decodes "
          "to teal then amber only when that count is 2; after E5 the three-frame payload loops green and blue; red (frame 0) decodes but is skipped.")


if __name__ == "__main__":
    main()
