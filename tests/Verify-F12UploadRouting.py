"""Verify F1.2 GIF routing and the D8 reply with the signed package as input."""

import argparse
from hashlib import sha256
from pathlib import Path
import struct

from unicorn import Uc, UC_ARCH_ARM, UC_HOOK_CODE, UC_MODE_MCLASS, UC_MODE_THUMB
from unicorn import arm_const as registers


def make_emulator(image):
    cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB | UC_MODE_MCLASS)
    cpu.mem_map(0x1000, 0xE000)
    cpu.mem_write(0x1000, image)
    cpu.mem_map(0x20000000, 0x4000)
    cpu.reg_write(registers.UC_ARM_REG_SP, 0x20003F00)
    return cpu


def read_word(cpu, address):
    return struct.unpack("<I", cpu.mem_read(address, 4))[0]


def check_upload_header(image, destination, storage_type, erase_mode, pages, selector):
    cpu = make_emulator(image)
    frame = bytes.fromhex("F1 CB 55 AC 38") + struct.pack(
        ">IBIHBBB", destination, storage_type, pages, 2 if storage_type == 2 else 0,
        200 if storage_type == 2 else 0, erase_mode, 0
    )
    cpu.mem_write(0x20002508, frame.ljust(256, bytes(1)))
    # Register values at the entrance to the F1 branch in the command dispatcher.
    for register, value in (
        (registers.UC_ARM_REG_R0, 0xF1),
        (registers.UC_ARM_REG_R1, 3),
        (registers.UC_ARM_REG_R5, 1),
        (registers.UC_ARM_REG_R6, 0),
        (registers.UC_ARM_REG_R7, 0x2000250C),
        (registers.UC_ARM_REG_SB, 0x2000031C),
        (registers.UC_ARM_REG_LR, selector),
    ):
        cpu.reg_write(register, value)
    cpu.emu_start(0x7A8D, 0x7BE2, count=2_000)
    assert cpu.reg_read(registers.UC_ARM_REG_PC) == 0x7BE2
    assert read_word(cpu, 0x20000314) == pages
    assert cpu.mem_read(0x2000004F, 1)[0] == 1, "Upload did not mark configuration for saving"
    blocks = struct.unpack("<H", cpu.mem_read(0x20000312, 2))[0]
    return read_word(cpu, 0x20000308), blocks


def check_upload_selector_query(image, selector):
    cpu = make_emulator(image)
    cpu.mem_write(0x20002508, bytes.fromhex("D8 CB 55 AC 38").ljust(256, bytes(1)))
    state = bytes([selector, 21, 9])
    cpu.mem_write(0x20000029, state)
    for register, value in (
        (registers.UC_ARM_REG_R6, 0),
        (registers.UC_ARM_REG_R8, 0x20002508),
        (registers.UC_ARM_REG_SB, 0x2000031C),
        (registers.UC_ARM_REG_SL, 0x20000338),
    ):
        cpu.reg_write(register, value)

    def skip_i2c_peripheral(emulator, address, size, data):
        if address == 0x8DCC:
            emulator.reg_write(registers.UC_ARM_REG_PC, emulator.reg_read(registers.UC_ARM_REG_LR))

    cpu.hook_add(UC_HOOK_CODE, skip_i2c_peripheral)
    cpu.emu_start(0x7C81, 0x7CBC, count=500)
    assert cpu.reg_read(registers.UC_ARM_REG_PC) == 0x7CBC
    assert bytes(cpu.mem_read(0x20000338, 4)) == bytes([0xD8]) + state
    assert bytes(cpu.mem_read(0x20000029, 3)) == state
    assert cpu.mem_read(0x2000004F, 1)[0] == 0


def check_gif_finalize(image, mode, selector, expected_selector):
    cpu = make_emulator(image)
    cpu.mem_write(0x2000001F, bytes([mode]))
    cpu.mem_write(0x20000029, bytes([selector]))
    cpu.mem_write(0x2000031C, bytes([1]))  # GIF upload
    for register, value in (
        (registers.UC_ARM_REG_R0, 0xF2),
        (registers.UC_ARM_REG_R4, 4),
        (registers.UC_ARM_REG_R5, 1),
        (registers.UC_ARM_REG_R6, 0),
        (registers.UC_ARM_REG_R7, 0x20002508),
        (registers.UC_ARM_REG_SB, 0x2000031C),
        (registers.UC_ARM_REG_FP, 0x20000056),
    ):
        cpu.reg_write(register, value)
    cpu.mem_write(0x20002508, bytes.fromhex("F2 CB 55 AC 38 01"))
    cpu.emu_start(0x88F1, 0x8982, count=1_000)
    assert cpu.reg_read(registers.UC_ARM_REG_PC) == 0x8982
    assert cpu.mem_read(0x2000031E, 1)[0] == mode

    # Model an intervening display state before F2 restores the mode it captured.
    cpu.mem_write(0x2000001F, bytes([5]))
    cpu.mem_write(0x2000250D, bytes([2]))
    cpu.reg_write(registers.UC_ARM_REG_R0, 0xF2)
    cpu.emu_start(0x88F1, 0x8982, count=1_000)
    assert cpu.reg_read(registers.UC_ARM_REG_PC) == 0x8982
    assert cpu.mem_read(0x2000001F, 1)[0] == mode
    assert cpu.mem_read(0x20000029, 1)[0] == expected_selector


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Official Gv_lcd_fw_update_N50_ICE_F1.2.exe")
    args = parser.parse_args()
    package = args.package.read_bytes()
    if sha256(package).hexdigest().upper() != "7B08371C48FB7B5FDFD3ED17677720E0C5EF3561E1FF4D7002B276E70F5D0F41":
        parser.error("This verification requires the documented F1.2 package hash.")
    image = package[19_932 : 19_932 + 56_404]

    checks = [
        ((0, 2, 1, 1, 0), (0, 1)),
        ((0, 2, 1, 1, 1), (0x01000000, 1)),
        ((0, 2, 2, 81, 0), (0, 1)),
        ((0x01300000, 1, 1, 426, 0), (0x01300000, 27)),
        ((0x01300000, 1, 2, 426, 0), (0x01300000, 2)),
    ]
    for inputs, expected in checks:
        assert check_upload_header(image, *inputs) == expected
    for selector in (0, 1, 2):
        check_upload_selector_query(image, selector)
    check_gif_finalize(image, 6, 1, 2)
    check_gif_finalize(image, 6, 2, 1)
    check_gif_finalize(image, 2, 1, 1)

    print("Verified F1 routing and save flag, D8 replies, and F2 GIF selector changes in emulation.")


if __name__ == "__main__":
    main()
