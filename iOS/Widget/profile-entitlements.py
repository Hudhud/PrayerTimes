"""Generate the widget's signing entitlements from its own provisioning profile."""
import datetime
import plistlib
import sys

with open(sys.argv[1], "rb") as source:
    profile = plistlib.load(source)
grants = profile["Entitlements"]
group = "group.dk.salahtimes.ios"
bundle = "dk.salahtimes.ios.widget"
identifier = grants.get("application-identifier")
if identifier not in [prefix + "." + bundle for prefix in profile["ApplicationIdentifierPrefix"]]:
    sys.exit(f"The widget profile must be registered to {bundle}.")
if group not in grants.get("com.apple.security.application-groups", []):
    sys.exit(f"The widget profile must include {group}.")
if profile["ExpirationDate"].replace(tzinfo=datetime.timezone.utc) <= datetime.datetime.now(datetime.timezone.utc):
    sys.exit("The widget provisioning profile has expired.")

entitlements = {"application-identifier": identifier, "com.apple.security.application-groups": [group]}
for key in ("com.apple.developer.team-identifier", "get-task-allow", "beta-reports-active"):
    if key in grants:
        entitlements[key] = grants[key]
with open(sys.argv[2], "wb") as destination:
    plistlib.dump(entitlements, destination)
