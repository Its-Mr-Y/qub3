#!/usr/bin/env python3
"""
Package a macOS .app bundle into a compressed Apple UDIF .dmg (UDZO)
containing an ISO-9660 + Rock Ridge 1.12 + Joliet filesystem with:
  - QUB3.app (preserving POSIX executable permissions)
  - Applications -> /Applications symlink
  - README-MAC-INSTALL.txt (unsigned Gatekeeper instructions)

Usage:
  uv run --with pycdlib python3 make-mac-dmg.py <path/to/QUB3-Native.app> <output.dmg> [volume_name]
"""

import base64
import io
import os
import plistlib
import stat
import struct
import sys
import tempfile
import uuid
import zlib

import pycdlib

README_TEXT = """QUB3 for macOS (Unsigned Test Build)
====================================

How to install & launch:
1. Drag QUB3.app into the Applications folder shortcut.
2. Because this is a free, unsigned build (not notarized with Apple),
   macOS Gatekeeper will block it on first launch.
   Open Terminal and run:

       xattr -cr /Applications/QUB3.app

3. Double-click QUB3 in Applications (or right-click -> Open).

Built as a Universal binary (Apple Silicon arm64 + Intel x86_64).
"""


def build_iso(app_src: str, iso_path: str, vol_ident: str) -> None:
    iso = pycdlib.PyCdlib()
    iso.new(
        interchange_level=3,
        joliet=3,
        rock_ridge="1.12",
        vol_ident=vol_ident[:32],
    )

    # Add README
    readme_bytes = README_TEXT.encode("utf-8")
    iso.add_fp(
        io.BytesIO(readme_bytes),
        len(readme_bytes),
        iso_path="/README_MAC.TXT;1",
        joliet_path="/README-MAC-INSTALL.txt",
        rr_name="README-MAC-INSTALL.txt",
        file_mode=stat.S_IFREG | 0o644,
    )

    # Add Applications symlink
    iso.add_symlink(
        symlink_path="/APPLICATIONS;1",
        rr_symlink_name="Applications",
        rr_path="/Applications",
        joliet_path="/Applications",
    )

    # Add QUB3.app directory tree
    app_root_name = "QUB3.app"
    iso.add_directory(
        iso_path="/QUB3_APP",
        joliet_path=f"/{app_root_name}",
        rr_name=app_root_name,
        file_mode=stat.S_IFDIR | 0o755,
    )

    # Map relative directory -> (iso_dir_path, joliet_dir_path)
    dir_map = {"": ("/QUB3_APP", f"/{app_root_name}")}
    iso_counter = 0

    for root, dirs, files in os.walk(app_src):
        dirs.sort()
        files.sort()
        rel_root = os.path.relpath(root, app_src)
        if rel_root == ".":
            rel_root = ""
        parent_iso, parent_joliet = dir_map[rel_root]

        for d in dirs:
            iso_counter += 1
            src_dir = os.path.join(root, d)
            rel_d = os.path.join(rel_root, d) if rel_root else d
            child_iso = f"{parent_iso}/D{iso_counter:05d}"
            child_joliet = f"{parent_joliet}/{d}"
            st = os.lstat(src_dir)
            mode = stat.S_IFDIR | (stat.S_IMODE(st.st_mode) or 0o755)
            iso.add_directory(
                iso_path=child_iso,
                joliet_path=child_joliet,
                rr_name=d,
                file_mode=mode,
            )
            dir_map[rel_d] = (child_iso, child_joliet)

        for f in files:
            iso_counter += 1
            src_file = os.path.join(root, f)
            child_iso = f"{parent_iso}/F{iso_counter:05d};1"
            child_joliet = f"{parent_joliet}/{f}"
            st = os.lstat(src_file)
            if stat.S_ISLNK(st.st_mode):
                target = os.readlink(src_file)
                iso.add_symlink(
                    symlink_path=child_iso,
                    rr_symlink_name=f,
                    rr_path=target,
                    joliet_path=child_joliet,
                )
            else:
                mode = stat.S_IFREG | stat.S_IMODE(st.st_mode)
                # Ensure anything inside Contents/MacOS is executable
                if rel_root.replace("\\", "/").endswith("Contents/MacOS"):
                    mode |= 0o755
                iso.add_file(
                    src_file,
                    iso_path=child_iso,
                    joliet_path=child_joliet,
                    rr_name=f,
                    file_mode=mode,
                )

    iso.write(iso_path)
    iso.close()


def wrap_iso_as_udzo_dmg(iso_path: str, dmg_path: str, vol_name: str) -> None:
    SECTOR_SIZE = 512
    CHUNK_SECTORS = 2048  # 1 MiB per zlib chunk
    CHUNK_BYTES = CHUNK_SECTORS * SECTOR_SIZE

    iso_size = os.path.getsize(iso_path)
    total_sectors = (iso_size + SECTOR_SIZE - 1) // SECTOR_SIZE

    chunks = []  # (entry_type, sector_start, sector_count, comp_offset, comp_len)
    data_fork_crc = 0
    uncomp_crc = 0
    comp_offset = 0

    os.makedirs(os.path.dirname(os.path.abspath(dmg_path)), exist_ok=True)
    with open(iso_path, "rb") as fin, open(dmg_path, "wb") as fout:
        sector_idx = 0
        while sector_idx < total_sectors:
            sec_count = min(CHUNK_SECTORS, total_sectors - sector_idx)
            raw = fin.read(sec_count * SECTOR_SIZE)
            if len(raw) < sec_count * SECTOR_SIZE:
                raw += b"\x00" * (sec_count * SECTOR_SIZE - len(raw))
            uncomp_crc = zlib.crc32(raw, uncomp_crc) & 0xFFFFFFFF

            if raw == b"\x00" * len(raw):
                # Zero-fill block (0x00000002)
                chunks.append((0x00000002, sector_idx, sec_count, comp_offset, 0))
            else:
                comp = zlib.compress(raw, level=6)
                if len(comp) < len(raw):
                    fout.write(comp)
                    data_fork_crc = zlib.crc32(comp, data_fork_crc) & 0xFFFFFFFF
                    chunks.append((0x80000005, sector_idx, sec_count, comp_offset, len(comp)))
                    comp_offset += len(comp)
                else:
                    fout.write(raw)
                    data_fork_crc = zlib.crc32(raw, data_fork_crc) & 0xFFFFFFFF
                    chunks.append((0x00000001, sector_idx, sec_count, comp_offset, len(raw)))
                    comp_offset += len(raw)

            sector_idx += sec_count

        # Terminator chunk
        chunks.append((0xFFFFFFFF, total_sectors, 0, comp_offset, 0))

        # Build mish block
        mish_cksum = struct.pack(">II", 2, 32) + struct.pack(">I", uncomp_crc) + b"\x00" * 124
        assert len(mish_cksum) == 136
        mish_hdr = struct.pack(
            ">4sIQQQII24s136sI",
            b"mish",
            1,              # Version
            0,              # SectorNumber
            total_sectors,  # SectorCount
            0,              # DataOffset
            CHUNK_SECTORS,  # BuffersNeeded
            0,              # BlockDescriptors
            b"\x00" * 24,   # Reserved
            mish_cksum,     # Checksum
            len(chunks),    # NumberOfBlockChunks
        )
        assert len(mish_hdr) == 204
        mish_body = b"".join(
            struct.pack(">IIQQQQ", etype, 0, s_start, s_cnt, c_off, c_len)
            for (etype, s_start, s_cnt, c_off, c_len) in chunks
        )
        mish_data = mish_hdr + mish_body

        plist_obj = {
            "resource-fork": {
                "blkx": [
                    {
                        "Attributes": "0x0050",
                        "CFName": f"{vol_name} (ISO-9660)",
                        "Data": mish_data,
                        "ID": "0",
                        "Name": f"{vol_name} (ISO-9660)",
                    }
                ]
            }
        }
        xml_bytes = plistlib.dumps(plist_obj, fmt=plistlib.FMT_XML, sort_keys=True)
        xml_offset = comp_offset
        xml_length = len(xml_bytes)
        fout.write(xml_bytes)

        # Master checksum: CRC32 over the concatenated 4-byte BE mish checksums
        master_crc = zlib.crc32(struct.pack(">I", uncomp_crc)) & 0xFFFFFFFF
        data_cksum_block = struct.pack(">II", 2, 32) + struct.pack(">I", data_fork_crc) + b"\x00" * 124
        main_cksum_block = struct.pack(">II", 2, 32) + struct.pack(">I", master_crc) + b"\x00" * 124

        koly = struct.pack(
            ">4sIIIQQQQQII16s136sQQ120s136sIQIII",
            b"koly",
            4,                  # Version
            512,                # HeaderSize
            1,                  # Flags
            0,                  # RunningDataForkOffset
            0,                  # DataForkOffset
            comp_offset,        # DataForkLength
            0,                  # RsrcForkOffset
            0,                  # RsrcForkLength
            1,                  # SegmentNumber
            1,                  # SegmentCount
            uuid.uuid4().bytes, # SegmentID
            data_cksum_block,   # DataChecksum
            xml_offset,         # XMLOffset
            xml_length,         # XMLLength
            b"\x00" * 120,      # Reserved1
            main_cksum_block,   # Checksum (Master)
            1,                  # ImageVariant (UDIF)
            total_sectors,      # SectorCount
            0, 0, 0,            # Reserved2..4
        )
        assert len(koly) == 512, f"koly len={len(koly)}"
        fout.write(koly)


def verify_dmg(dmg_path: str) -> None:
    size = os.path.getsize(dmg_path)
    with open(dmg_path, "rb") as f:
        f.seek(size - 512)
        koly = f.read(512)
        magic, ver, hdr_sz = struct.unpack(">4sII", koly[:12])
        assert magic == b"koly" and ver == 4 and hdr_sz == 512, "Invalid koly trailer"
        data_len = struct.unpack(">Q", koly[32:40])[0]
        xml_off, xml_len = struct.unpack(">QQ", koly[216:232])
        total_sectors = struct.unpack(">Q", koly[492:500])[0]
        f.seek(xml_off)
        plist = plistlib.loads(f.read(xml_len))
        mish = plist["resource-fork"]["blkx"][0]["Data"]
        assert mish[:4] == b"mish", "Invalid mish header"
        expected_crc = struct.unpack(">I", mish[72:76])[0]
        nchunks = struct.unpack(">I", mish[200:204])[0]

        # Reconstruct ISO in temp file to verify zlib + CRC32 + Rock Ridge entries
        with tempfile.NamedTemporaryFile(suffix=".iso") as tmp:
            actual_crc = 0
            for i in range(nchunks):
                off = 204 + i * 40
                etype, _, s_start, s_cnt, c_off, c_len = struct.unpack(">IIQQQQ", mish[off:off + 40])
                if etype == 0xFFFFFFFF:
                    break
                elif etype == 0x00000002:
                    raw = b"\x00" * (s_cnt * 512)
                elif etype == 0x80000005:
                    f.seek(c_off)
                    raw = zlib.decompress(f.read(c_len))
                elif etype == 0x00000001:
                    f.seek(c_off)
                    raw = f.read(c_len)
                else:
                    raise ValueError(f"Unknown chunk type {etype:#x}")
                assert len(raw) == s_cnt * 512
                actual_crc = zlib.crc32(raw, actual_crc) & 0xFFFFFFFF
                tmp.write(raw)
            tmp.flush()
            assert actual_crc == expected_crc, f"CRC mismatch: {actual_crc:#x} != {expected_crc:#x}"

            iso = pycdlib.PyCdlib()
            iso.open(tmp.name)
            entries = [e.file_identifier().decode("utf-8", "ignore") for e in iso.list_children(rr_path="/")]
            exe_rec = iso.get_record(rr_path="/QUB3.app/Contents/MacOS/QUB3 Native Preview")
            app_link = iso.get_record(rr_path="/Applications")
            exe_mode = exe_rec.rock_ridge.get_file_mode()
            link_target = app_link.rock_ridge.symlink_path().decode("utf-8")
            iso.close()
            assert (exe_mode & 0o111) == 0o111, f"Executable bit missing: {oct(exe_mode)}"
            assert link_target == "/Applications", f"Bad Applications symlink: {link_target}"
            print(
                f"VERIFIED DMG OK: {size / (1024*1024):.1f} MB compressed "
                f"({total_sectors * 512 / (1024*1024):.1f} MB uncompressed), "
                f"exe_mode={oct(exe_mode)}, Applications->{link_target}"
            )


def main():
    if len(sys.argv) < 3:
        print("Usage: make-mac-dmg.py <app_dir> <output.dmg> [volume_name]", file=sys.stderr)
        sys.exit(2)
    app_src = sys.argv[1]
    dmg_out = sys.argv[2]
    vol_name = sys.argv[3] if len(sys.argv) > 3 else "QUB3"

    with tempfile.NamedTemporaryFile(suffix=".iso", delete=False) as tmp_iso:
        iso_path = tmp_iso.name
    try:
        print(f"Building ISO-9660 + Rock Ridge + Joliet from {app_src} ...")
        build_iso(app_src, iso_path, vol_name)
        print(f"Wrapping into UDIF UDZO .dmg at {dmg_out} ...")
        wrap_iso_as_udzo_dmg(iso_path, dmg_out, vol_name)
        print("Verifying .dmg integrity and Rock Ridge permissions ...")
        verify_dmg(dmg_out)
    finally:
        if os.path.exists(iso_path):
            os.unlink(iso_path)


if __name__ == "__main__":
    main()
