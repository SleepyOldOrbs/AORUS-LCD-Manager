"""Verify F1.2 sensor decoding and screen 02 rendering with the signed package as data."""

import argparse
from hashlib import sha256
from pathlib import Path
import struct

from unicorn import Uc, UC_ARCH_ARM, UC_MODE_MCLASS, UC_MODE_THUMB
from unicorn import arm_const as registers


RAM = 0x20000000
RETURN_ADDRESS = 0x1100
TELEMETRY = bytes.fromhex("E3 CB 55 AC 38 2B 07 20 25 03 84 04 B0 28 00 3C 00 83")


def byte(cpu, offset):
    return cpu.mem_read(RAM + offset, 1)[0]


def halfword(cpu, offset):
    return struct.unpack("<H", cpu.mem_read(RAM + offset, 2))[0]


def run(cpu, start, stop):
    cpu.reg_write(registers.UC_ARM_REG_SP, RAM + 0x4000)
    cpu.reg_write(registers.UC_ARM_REG_LR, RETURN_ADDRESS | 1)
    cpu.emu_start(start | 1, stop, count=2_000)
    assert cpu.reg_read(registers.UC_ARM_REG_PC) == stop


def receive_telemetry(cpu, initialized):
    cpu.mem_write(RAM + 0x2508, TELEMETRY.ljust(256, b"\0"))
    cpu.mem_write(RAM + 0x2608, b"\x02" + bytes(511))  # Saved screen 02, overlays disabled.
    cpu.mem_write(RAM + 0x1F, b"\x0B")  # Active original loop.
    cpu.mem_write(RAM + 0x45, b"\x01")  # Active temperature overlay enabled.
    cpu.mem_write(RAM + 0x52, bytes([initialized]))
    cpu.reg_write(registers.UC_ARM_REG_R0, 0xE3)
    cpu.reg_write(registers.UC_ARM_REG_R5, 1)
    cpu.reg_write(registers.UC_ARM_REG_R6, 0)
    run(cpu, 0x7EF4, 0x7F58)
    metrics = (
        halfword(cpu, 0x62), halfword(cpu, 0x64), byte(cpu, 0x23), halfword(cpu, 0x68),
        halfword(cpu, 0x66), byte(cpu, 0x24), halfword(cpu, 0x6A), halfword(cpu, 0x6C),
    )
    assert metrics == (43, 1824, 37, 900, 1200, 40, 60, 131)
    assert (byte(cpu, 0x1F), byte(cpu, 0x45)) == ((0x0B, 1) if initialized else (2, 0))
    assert byte(cpu, 0x52) == 1


def start_metric_rotation(cpu, slot, fps, power):
    cpu.mem_write(RAM + 0x1F, b"\x02")
    cpu.mem_write(RAM + 0x25, bytes([slot]))
    cpu.mem_write(RAM + 0x45, b"\0" * 6 + b"\x01\x01")  # Enable FPS and TGP only.
    cpu.mem_write(RAM + 0x6A, struct.pack("<4H", fps, power, 0, 1))


def check_rendering(cpu):
    # 0x2B88 is the widget selector called from the built-in 02 renderer at 0x9106.
    start_metric_rotation(cpu, slot=6, fps=60, power=131)
    run(cpu, 0x2B88, 0x25BC)  # Entry to the FPS digit renderer.
    assert cpu.reg_read(registers.UC_ARM_REG_R0) == 60

    start_metric_rotation(cpu, slot=6, fps=0, power=131)
    run(cpu, 0x2B88, RETURN_ADDRESS)
    assert byte(cpu, 0x25) == 7  # Zero FPS skips its renderer and advances to TGP.
    run(cpu, 0x2B88, 0x32E0)  # Entry to the TGP digit renderer.
    assert cpu.reg_read(registers.UC_ARM_REG_R0) == 131

    start_metric_rotation(cpu, slot=7, fps=60, power=0)
    run(cpu, 0x2B88, RETURN_ADDRESS)
    assert byte(cpu, 0x25) == 0  # Zero TGP skips its renderer and wraps the rotation.

    for value, expected in [(131, (1, 3, 1)), (1310, (3, 1, 0))]:
        cpu.reg_write(registers.UC_ARM_REG_R0, value)
        run(cpu, 0x32E0, 0x3314)  # Stop after digit extraction, before drawing.
        hundreds = cpu.reg_read(registers.UC_ARM_REG_R7)
        tens = cpu.reg_read(registers.UC_ARM_REG_SL)
        stack = cpu.reg_read(registers.UC_ARM_REG_SP)
        ones = struct.unpack("<I", cpu.mem_read(stack, 4))[0]
        assert (hundreds, tens, ones) == expected


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Official Gv_lcd_fw_update_N50_ICE_F1.2.exe")
    package = parser.parse_args().package.read_bytes()
    if sha256(package).hexdigest().upper() != "7B08371C48FB7B5FDFD3ED17677720E0C5EF3561E1FF4D7002B276E70F5D0F41":
        parser.error("This verification requires the documented F1.2 package hash.")

    cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB | UC_MODE_MCLASS)
    cpu.mem_map(0x1000, 0xE000)
    cpu.mem_write(0x1000, package[19_932 : 19_932 + 56_404])
    cpu.mem_map(RAM, 0x4000)
    receive_telemetry(cpu, initialized=False)
    receive_telemetry(cpu, initialized=True)
    check_rendering(cpu)
    print("Verified E3 decoding and configuration reload, zero-value FPS/TGP skips, and raw TGP digits.")


if __name__ == "__main__":
    main()
