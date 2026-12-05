#!/usr/bin/env python3
"""
Download country flags from flagcdn.com (public domain / CC0 compatible).
Flags are downloaded as PNG at 160px width to match the game's FlagLibrary expectations.
"""

import os
import sys
import requests
from pathlib import Path

# Country codes that need flags (from modern_world scenario - 50 countries)
ALL_COUNTRIES = [
    "TUR", "DEU", "GBR", "RUS", "USA", "FRA", "ITA", "JPN", "POL", "CHN",
    "ESP", "SWE", "NOR", "FIN", "DNK", "NLD", "BEL", "CHE", "AUT", "CZE",
    "HUN", "ROU", "BGR", "GRC", "SRB", "CAN", "MEX", "BRA", "ARG", "AUS",
    "NZL", "ZAF", "IND", "IDN", "IRN", "IRQ", "EGY", "SAU", "KOR", "PRK",
    "THA", "PHL", "AFG", "ETH", "UKR", "MNG", "PER", "CHL", "VEN", "COL"
]

# Already existing flags (13 + unknown)
EXISTING_FLAGS = {
    "bra", "chn", "deu", "egy", "fra", "gbr", "ind", "irn",
    "isr", "jpn", "rus", "sau", "tur", "usa"
}

FLAGS_DIR = Path("/Users/rogue/Desktop/RogueWorld_Godot/Assets/flags")

# flagcdn.com provides flags at https://flagcdn.com/w160/{code}.png
# where code is lowercase ISO 3166-1 alpha-2
# We need to map ISO A3 to ISO alpha-2
ISO_A3_TO_A2 = {
    "TUR": "tr", "DEU": "de", "GBR": "gb", "RUS": "ru", "USA": "us",
    "FRA": "fr", "ITA": "it", "JPN": "jp", "POL": "pl", "CHN": "cn",
    "ESP": "es", "SWE": "se", "NOR": "no", "FIN": "fi", "DNK": "dk",
    "NLD": "nl", "BEL": "be", "CHE": "ch", "AUT": "at", "CZE": "cz",
    "HUN": "hu", "ROU": "ro", "BGR": "bg", "GRC": "gr", "SRB": "rs",
    "CAN": "ca", "MEX": "mx", "BRA": "br", "ARG": "ar", "AUS": "au",
    "NZL": "nz", "ZAF": "za", "IND": "in", "IDN": "id", "IRN": "ir",
    "IRQ": "iq", "EGY": "eg", "SAU": "sa", "KOR": "kr", "PRK": "kp",
    "THA": "th", "PHL": "ph", "AFG": "af", "ETH": "et", "UKR": "ua",
    "MNG": "mn", "PER": "pe", "CHL": "cl", "VEN": "ve", "COL": "co"
}

BASE_URL = "https://flagcdn.com/w160/{}.png"

def download_flag(iso_a3: str) -> bool:
    """Download a single flag from flagcdn.com"""
    iso_a2 = ISO_A3_TO_A2.get(iso_a3)
    if not iso_a2:
        print(f"  ⚠ No ISO A2 mapping for {iso_a3}")
        return False

    url = BASE_URL.format(iso_a2.lower())
    output_path = FLAGS_DIR / f"{iso_a3.lower()}.png"

    try:
        response = requests.get(url, timeout=10)
        response.raise_for_status()

        # Verify it's a valid PNG
        if response.content[:8] != b'\x89PNG\r\n\x1a\n':
            print(f"  ✗ {iso_a3}: Downloaded content is not a valid PNG")
            return False

        output_path.write_bytes(response.content)
        print(f"  ✓ {iso_a3} -> {output_path.name} ({len(response.content)} bytes)")
        return True

    except requests.RequestException as e:
        print(f"  ✗ {iso_a3}: Download failed - {e}")
        return False

def main():
    print("=" * 60)
    print("Rogue World - Flag Downloader")
    print("=" * 60)
    print(f"Flags directory: {FLAGS_DIR}")
    print(f"Total countries: {len(ALL_COUNTRIES)}")
    print(f"Existing flags: {len(EXISTING_FLAGS)}")
    print()

    # Check which flags are missing
    missing = [c for c in ALL_COUNTRIES if c.lower() not in EXISTING_FLAGS]
    print(f"Missing flags: {len(missing)}")
    print(f"  {', '.join(missing)}")
    print()

    if not missing:
        print("All flags already present!")
        return

    print("Downloading missing flags from flagcdn.com...")
    print()

    success = 0
    failed = 0

    for iso_a3 in missing:
        if download_flag(iso_a3):
            success += 1
        else:
            failed += 1

    print()
    print("=" * 60)
    print(f"Complete: {success} downloaded, {failed} failed")
    print("=" * 60)

    if failed > 0:
        sys.exit(1)

if __name__ == "__main__":
    main()