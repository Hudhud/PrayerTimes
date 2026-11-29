"""Build and verify the signed iPhone IPA on a GitHub-hosted macOS runner."""

import base64
from contextlib import ExitStack
from datetime import datetime, timezone
import hashlib
import os
from pathlib import Path
import plistlib
import re
import secrets
import shlex
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from uuid import UUID

APP = "dk.salahtimes.ios"
WIDGET = APP + ".widget"
GROUP = "group.dk.salahtimes.ios"
GROUPS = "com.apple.security.application-groups"
TEAM = "com.apple.developer.team-identifier"


def take_secret(name):
    value = os.environ.pop(name, "")
    if not value:
        raise ValueError(f"Set {name} in ios-beta.")
    return value


def write_secret(path, name):
    encoded = take_secret(name)
    path.write_bytes(base64.b64decode("".join(encoded.split()), validate=True))


def validate_profile(profile, bundle, fingerprint):
    grants = profile["Entitlements"]
    if (grants.get("beta-reports-active") is not True or grants.get("get-task-allow")
            or "ProvisionedDevices" in profile or profile.get("ProvisionsAllDevices")):
        raise ValueError(f"{bundle} requires an App Store Connect distribution profile.")
    if profile["ExpirationDate"].replace(tzinfo=timezone.utc) <= datetime.now(timezone.utc):
        raise ValueError(f"The provisioning profile for {bundle} has expired.")
    identifiers = [prefix + "." + bundle for prefix in profile["ApplicationIdentifierPrefix"]]
    if grants.get("application-identifier") not in identifiers or grants.get(TEAM) not in profile["TeamIdentifier"]:
        raise ValueError(f"The provisioning profile does not authorize {bundle}.")
    if GROUP not in grants.get(GROUPS, []):
        raise ValueError(f"The profile for {bundle} must include {GROUP}.")
    if not any(hashlib.sha1(cert).hexdigest().upper() == fingerprint for cert in profile["DeveloperCertificates"]):
        raise ValueError(f"The profile for {bundle} does not contain the supplied distribution certificate.")


def validate_signed_bundle(info, signed, profile, bundle, version, build):
    if (info["CFBundleIdentifier"] != bundle or info["CFBundleVersion"] != build
            or info["CFBundleShortVersionString"] != version):
        raise ValueError(f"Unexpected bundle ID or version in the packaged {bundle}.")
    grants = profile["Entitlements"]
    if (signed.get("application-identifier") != grants["application-identifier"]
            or signed.get(TEAM) != grants[TEAM] or GROUP not in signed.get(GROUPS, [])
            or signed.get("get-task-allow")):
        raise ValueError(f"Unexpected signed entitlements in the packaged {bundle}.")


def prepare(temporary, cleanup):
    build = os.environ["BUILD_NUMBER"]
    if not re.fullmatch(r"[1-9][0-9]*", build):
        raise ValueError("The iOS build number must be a positive integer.")
    p12 = temporary / "distribution.p12"
    write_secret(p12, "IOS_DISTRIBUTION_P12_BASE64")
    p12_password = take_secret("IOS_DISTRIBUTION_P12_PASSWORD")
    profile_files = {APP: temporary / "app.mobileprovision", WIDGET: temporary / "widget.mobileprovision"}
    write_secret(profile_files[APP], "IOS_APP_PROFILE_BASE64")
    write_secret(profile_files[WIDGET], "IOS_WIDGET_PROFILE_BASE64")

    keychain = temporary / "signing.keychain-db"
    password = secrets.token_hex(32)
    previous = shlex.split(subprocess.check_output(["security", "list-keychains", "-d", "user"], text=True))
    subprocess.run(["security", "create-keychain", "-p", password, keychain], check=True)
    cleanup.callback(subprocess.run, ["security", "delete-keychain", keychain], check=True)
    cleanup.callback(subprocess.run, ["security", "list-keychains", "-d", "user", "-s", *previous], check=True)
    subprocess.run(["security", "list-keychains", "-d", "user", "-s", keychain, *previous], check=True)
    subprocess.run(["security", "set-keychain-settings", "-lut", "3600", keychain], check=True)
    subprocess.run(["security", "unlock-keychain", "-p", password, keychain], check=True)
    subprocess.run(["security", "import", p12, "-k", keychain, "-f", "pkcs12", "-P", p12_password,
                    "-T", "/usr/bin/codesign"], check=True, stdout=subprocess.DEVNULL)
    subprocess.run(["security", "set-key-partition-list", "-S", "apple-tool:,apple:,codesign:",
                    "-s", "-k", password, keychain], check=True, stdout=subprocess.DEVNULL)
    identities = subprocess.check_output(["security", "find-identity", "-v", "-p", "codesigning", keychain], text=True)
    fingerprints = re.findall(r'^\s*\d+\) ([0-9A-F]{40}) "Apple Distribution:', identities, re.MULTILINE)
    if len(fingerprints) != 1:
        raise ValueError("The P12 must contain one valid Apple Distribution identity and its private key.")
    fingerprint = fingerprints[0]

    profiles = {}
    for bundle, path in profile_files.items():
        profiles[bundle] = plistlib.loads(subprocess.check_output(["security", "cms", "-D", "-i", path]))
        validate_profile(profiles[bundle], bundle, fingerprint)
    if profiles[APP]["Entitlements"][TEAM] != profiles[WIDGET]["Entitlements"][TEAM]:
        raise ValueError("The app and widget profiles must use the same Apple Developer team.")

    profile_uuid = profiles[APP]["UUID"]
    if str(UUID(profile_uuid)) != profile_uuid.lower():
        raise ValueError("The host profile must have a canonical UUID.")
    directory = Path.home() / "Library/Developer/Xcode/UserData/Provisioning Profiles"
    directory.mkdir(parents=True, exist_ok=True)
    installed = directory / (profile_uuid + ".mobileprovision")
    if installed.exists():
        if installed.read_bytes() != profile_files[APP].read_bytes():
            raise ValueError("A different signing profile with the same UUID is already installed.")
    else:
        cleanup.callback(installed.unlink, missing_ok=True)
        shutil.copyfile(profile_files[APP], installed)

    ipa = Path(os.environ["RUNNER_TEMP"]) / "SalahTimes.ipa"
    subprocess.run([
        "dotnet", "publish", "iOS/SalahTimes.iOS.csproj", "-c", "Release", "-r", "ios-arm64",
        "-p:ArchiveOnBuild=true", "-p:BuildIpa=true", f"-p:ApplicationVersion={build}", f"-p:CodesignKey={fingerprint}",
        f"-p:CodesignKeychain={keychain}", f"-p:CodesignProvision={profile_uuid}",
        f"-p:WidgetProvisioningProfile={profile_files[WIDGET]}", f"-p:IpaPackagePath={ipa}",
    ], check=True)
    subprocess.run(["ditto", "-x", "-k", ipa, temporary], check=True)
    app, = (temporary / "Payload").glob("*.app")
    widget = app / "PlugIns/SalahWidget.appex"
    subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)
    version = plistlib.loads((app / "Info.plist").read_bytes())["CFBundleShortVersionString"]
    # codesign treats a requirement prefixed by '=' as inline text (Apple TN3127).
    requirement = f'=certificate leaf = H"{fingerprint}"'
    for bundle, path in ((APP, app), (WIDGET, widget)):
        subprocess.run(["codesign", "--verify", "--strict", "-R", requirement, path], check=True)
        if (path / "embedded.mobileprovision").read_bytes() != profile_files[bundle].read_bytes():
            raise ValueError(f"The packaged {bundle} contains a different provisioning profile.")
        signed = plistlib.loads(subprocess.check_output(["codesign", "--display", "--entitlements", "-", "--xml", path]))
        info = plistlib.loads((path / "Info.plist").read_bytes())
        validate_signed_bundle(info, signed, profiles[bundle], bundle, version, build)
    print(f"Verified iPhone app and widget {version} ({build}).")


if __name__ == "__main__":
    os.umask(0o077)
    try:
        with TemporaryDirectory(dir=os.environ["RUNNER_TEMP"]) as temp, ExitStack() as cleanup:
            prepare(Path(temp), cleanup)
    except subprocess.CalledProcessError as error:
        # Some security commands receive passwords as arguments. Report only the executable.
        sys.exit(f"{error.cmd[0]} failed with exit code {error.returncode}.")
    except (ValueError, KeyError, OSError, plistlib.InvalidFileException) as error:
        sys.exit(str(error))
