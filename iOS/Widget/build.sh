#!/bin/bash
set -euo pipefail

source_dir=$(cd "$(dirname "$0")" && pwd)
output=$1
runtime=$2
app_version=$3
build_number=$4
signing=$5
profile=$6

case "$runtime" in
    iossimulator-arm64) sdk=iphonesimulator; arch=arm64; triple=arm64-apple-ios16.0-simulator ;;
    iossimulator-x64)   sdk=iphonesimulator; arch=x86_64; triple=x86_64-apple-ios16.0-simulator ;;
    ios-arm64)          sdk=iphoneos; arch=arm64; triple=arm64-apple-ios16.0 ;;
    *) echo "Unsupported widget runtime '$runtime'. Set RuntimeIdentifier to ios-arm64, iossimulator-arm64, or iossimulator-x64." >&2; exit 1 ;;
esac

mkdir -p "$output/products"
if [[ "$sdk" == iphoneos && "$signing" != false ]]; then
    if [[ ! -f "$profile" ]]; then
        echo "Set -p:WidgetProvisioningProfile=/path/to/widget.mobileprovision for dk.salahtimes.ios.widget. Both profiles must enable group.dk.salahtimes.ios." >&2
        exit 1
    fi
    security cms -D -i "$profile" -o "$output/profile.plist"
    python3 "$source_dir/profile-entitlements.py" "$output/profile.plist" "$output/widget.xcent"
else
    cp "$source_dir/AppGroup.entitlements" "$output/widget.xcent"
fi

# Xcode embeds simulated entitlements in the simulator Mach-O. Device bundles
# are signed later by .NET with the same identity as the containing app.
code_signing=(CODE_SIGNING_ALLOWED=NO)
if [[ "$sdk" == iphonesimulator ]]; then
    code_signing=(CODE_SIGNING_ALLOWED=YES CODE_SIGN_IDENTITY=-)
fi

xcodebuild -quiet -project "$source_dir/SalahWidget.xcodeproj" -target SalahWidget \
    -configuration Release -sdk "$sdk" ARCHS="$arch" ONLY_ACTIVE_ARCH=NO \
    "${code_signing[@]}" "CONFIGURATION_BUILD_DIR=$output/products" \
    "OBJROOT=$output/intermediates" "SYMROOT=$output" \
    "MARKETING_VERSION=$app_version" "CURRENT_PROJECT_VERSION=$build_number" build

extension="$output/products/SalahWidget.appex"
if [[ "$sdk" == iphoneos && "$signing" != false ]]; then
    cp "$profile" "$extension/embedded.mobileprovision"
else
    rm -f "$extension/embedded.mobileprovision"
fi
# .NET compares bundle directory timestamps before copying an extension.
touch "$extension"

xcrun --sdk "$sdk" swiftc -parse-as-library -O -emit-library -static \
    -target "$triple" -sdk "$(xcrun --sdk "$sdk" --show-sdk-path)" \
    -module-name SalahWidgetReload "$source_dir/Reload.swift" -o "$output/libSalahWidgetReload.a"
