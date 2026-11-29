"""Build Salah Times' local place index from the GeoNames Denmark ZIP files."""

import argparse
import json
import zipfile
from pathlib import Path

from validate_catalogs import CITIES, validate_danish

POPULATED = {"PPL", "PPLL", "PPLA", "PPLA2", "PPLA3", "PPLA4", "PPLC"}


def rows(archive):
    with zipfile.ZipFile(archive) as source:
        return [line.split("\t") for line in source.read("DK.txt").decode("utf-8").splitlines()]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("places", type=Path)
    parser.add_argument("postal", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()

    source = rows(args.places)
    municipalities = {
        (row[10], row[11]): row[1].removesuffix(" Municipality")
        for row in source
        if row[7] == "ADM2"
    }
    localities = []
    for row in source:
        geoname_id, name, _ascii, _aliases, latitude, longitude, _class, code = row[:8]
        if code not in POPULATED and geoname_id not in CITIES:
            continue
        place_id, name, lat, lon = CITIES.get(
            geoname_id, (f"sted-{geoname_id}", name, round(float(latitude), 5), round(float(longitude), 5))
        )
        localities.append({
            "id": place_id,
            "name": name,
            "area": municipalities.get((row[10], row[11]), ""),
            "latitude": lat,
            "longitude": lon,
        })

    postcodes = {}
    for row in rows(args.postal):
        country, code, name, _region, _region_code, municipality = row[:6]
        if country != "DK" or len(code) != 4 or not code.isascii() or not code.isdigit():
            continue
        place_id = f"post-{code}"
        # Each Danish code gets one representative point from the postal file.
        postcodes.setdefault(place_id, {
            "id": place_id,
            "name": name,
            "area": municipality,
            "latitude": round(float(row[9]), 5),
            "longitude": round(float(row[10]), 5),
            "postalCode": code,
        })

    result = [*localities, *postcodes.values()]
    validate_danish(result)
    args.output.write_text(json.dumps(result, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{len(localities)} localities, {len(postcodes)} postal codes")


if __name__ == "__main__":
    main()
