"""Validate the GeoNames snapshots shared by the website and native apps."""

import argparse
import json
import re
from pathlib import Path
from zoneinfo import ZoneInfo, ZoneInfoNotFoundError

# Existing routes keep their established names and coordinates.
CITIES = {
    "2618425": ("koebenhavn", "København", 55.6759142, 12.5691285),
    "2615876": ("odense", "Odense", 55.4037560, 10.4023700),
    "2624652": ("aarhus", "Aarhus", 56.1629390, 10.2039210),
    "2624886": ("aalborg", "Aalborg", 57.0488195, 9.9217470),
}
DANISH_ANCHORS = {city[0]: city[1:] for city in CITIES.values()}
DANISH_ZONE = "Europe/Copenhagen"
WORLD_ANCHORS = {
    "city-1850147": ("JP", "Asia/Tokyo"),
    "city-2147714": ("AU", "Australia/Sydney"),
    "city-2643743": ("GB", "Europe/London"),
    "city-3369157": ("ZA", "Africa/Johannesburg"),
    "city-3435910": ("AR", "America/Argentina/Buenos_Aires"),
    "city-5128581": ("US", "America/New_York"),
    "city-6058560": ("CA", "America/Toronto"),
}

# Floors leave room for routine source changes and catch large omissions.
MIN_DANISH_LOCALITIES = 6500
MIN_DANISH_POSTCODES = 1000
MIN_WORLD_CITIES = 60000
MIN_WORLD_COUNTRIES = 220


def validate_rows(places, id_pattern):
    if not isinstance(places, list):
        raise ValueError("The catalog must be a JSON array")

    by_id = {}
    for index, place in enumerate(places, 1):
        place_id = place.get("id") if isinstance(place, dict) else None
        if not isinstance(place_id, str) or not re.fullmatch(id_pattern, place_id):
            raise ValueError(f"Row {index}: invalid place ID {place_id!r}")
        if place_id in by_id:
            raise ValueError(f"Duplicate place ID {place_id}")
        if not isinstance(place.get("name"), str) or not place["name"].strip():
            raise ValueError(f"{place_id}: missing name")
        if not isinstance(place.get("area"), str):
            raise ValueError(f"{place_id}: invalid area")
        for field, limit in (("latitude", 90), ("longitude", 180)):
            value = place.get(field)
            if type(value) not in (int, float) or not -limit <= value <= limit:
                raise ValueError(f"{place_id}: invalid {field} {value!r}")
        by_id[place_id] = place
    return by_id


def validate_danish(places):
    by_id = validate_rows(places, r"(?:koebenhavn|odense|aarhus|aalborg|sted-[1-9][0-9]*|post-[0-9]{4})")
    postcodes = 0
    for place_id, place in by_id.items():
        if place.get("timeZoneId", DANISH_ZONE) != DANISH_ZONE or place.get("countryCode", "DK") != "DK":
            raise ValueError(f"{place_id}: invalid Danish zone or country")
        if place_id.startswith("post-"):
            if place.get("postalCode") != place_id[5:]:
                raise ValueError(f"{place_id}: mismatched postalCode")
            postcodes += 1
        elif place.get("postalCode") is not None:
            raise ValueError(f"{place_id}: a named place must have no postalCode")

    localities = len(by_id) - postcodes
    if localities < MIN_DANISH_LOCALITIES or postcodes < MIN_DANISH_POSTCODES:
        raise ValueError(f"Insufficient Danish coverage: {localities} localities, {postcodes} postcodes")

    for place_id, expected in DANISH_ANCHORS.items():
        place = by_id.get(place_id, {})
        if (place.get("name"), place.get("latitude"), place.get("longitude")) != expected:
            raise ValueError(f"Missing or changed established Danish place {place_id}")
    if "post-8000" not in by_id:
        raise ValueError("Missing established lookup post-8000")


def validate_world(places):
    by_id = validate_rows(places, r"city-[1-9][0-9]*")
    countries = set()
    zones = set()
    for place_id, place in by_id.items():
        country = place.get("countryCode")
        if not isinstance(country, str) or not re.fullmatch(r"[A-Z]{2}", country) or country == "DK":
            raise ValueError(f"{place_id}: invalid worldwide country {country!r}")
        if place.get("postalCode") is not None:
            raise ValueError(f"{place_id}: a worldwide city must have no postalCode")
        countries.add(country)
        zone = place.get("timeZoneId")
        if not isinstance(zone, str) or not zone:
            raise ValueError(f"{place_id}: missing time zone")
        if zone not in zones:
            try:
                ZoneInfo(zone)
            except (ValueError, ZoneInfoNotFoundError) as error:
                raise ValueError(f"{place_id}: invalid time zone {zone!r}") from error
            zones.add(zone)

    if len(by_id) < MIN_WORLD_CITIES or len(countries) < MIN_WORLD_COUNTRIES:
        raise ValueError(f"Insufficient worldwide coverage: {len(by_id)} cities, {len(countries)} countries")

    for place_id, expected in WORLD_ANCHORS.items():
        place = by_id.get(place_id, {})
        if (place.get("countryCode"), place.get("timeZoneId")) != expected:
            raise ValueError(f"Missing or changed worldwide anchor {place_id}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("data", type=Path)
    args = parser.parse_args()
    for filename, validate in (("prayer-places.json", validate_danish), ("prayer-cities-world.json", validate_world)):
        places = json.loads((args.data / filename).read_text(encoding="utf-8"))
        validate(places)
        print(f"Validated {len(places):,} entries in {filename}")


if __name__ == "__main__":
    main()
