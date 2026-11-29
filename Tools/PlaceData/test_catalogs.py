import json
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

from validate_catalogs import validate_danish, validate_world

TOOLS = Path(__file__).resolve().parent
DATA = TOOLS.parents[1] / "Web" / "wwwroot" / "data"


class SnapshotTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.danish = json.loads((DATA / "prayer-places.json").read_text(encoding="utf-8"))
        cls.world = json.loads((DATA / "prayer-cities-world.json").read_text(encoding="utf-8"))

    def test_shipped_catalogs(self):
        validate_danish(self.danish)
        validate_world(self.world)

    def test_duplicate_danish_id(self):
        with self.assertRaisesRegex(ValueError, "Duplicate place ID"):
            validate_danish([self.danish[0], self.danish[0]])

    def test_world_id_must_keep_its_namespace(self):
        with self.assertRaisesRegex(ValueError, "invalid place ID"):
            validate_world([{**self.world[0], "id": "london"}])

    def test_coordinates_must_be_finite_and_in_range(self):
        for field, value in (("latitude", float("nan")), ("longitude", float("inf")), ("latitude", -91), ("longitude", 181)):
            with self.subTest(field=field, value=value), self.assertRaisesRegex(ValueError, f"invalid {field}"):
                validate_world([{**self.world[0], field: value}])

    def test_city_requires_a_resolvable_time_zone(self):
        for zone in ("", "Europe/Nowhere"):
            with self.subTest(zone=zone), self.assertRaisesRegex(ValueError, "time zone"):
                validate_world([{**self.world[0], "timeZoneId": zone}])

    def test_established_slugs_are_required(self):
        with self.assertRaisesRegex(ValueError, "koebenhavn"):
            validate_danish([place for place in self.danish if place["id"] != "koebenhavn"])
        with self.assertRaisesRegex(ValueError, "city-2643743"):
            validate_world([place for place in self.world if place["id"] != "city-2643743"])


class ImportTests(unittest.TestCase):
    def test_empty_world_feed_does_not_replace_published_catalog(self):
        with tempfile.TemporaryDirectory() as directory:
            temporary = Path(directory)
            source = temporary / "cities5000.zip"
            with zipfile.ZipFile(source, "w") as archive:
                archive.writestr("cities5000.txt", "")
            countries = temporary / "countryInfo.txt"
            regions = temporary / "admin1CodesASCII.txt"
            countries.touch()
            regions.touch()
            output = temporary / "published.json"
            output.write_text("published bytes", encoding="utf-8")

            result = subprocess.run(
                [sys.executable, "-B", TOOLS / "import_world_cities.py", source, countries, regions, output],
                capture_output=True, text=True,
            )

            self.assertNotEqual(0, result.returncode)
            self.assertIn("coverage", result.stderr)
            self.assertEqual("published bytes", output.read_text(encoding="utf-8"))
