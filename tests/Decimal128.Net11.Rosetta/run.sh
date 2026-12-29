#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 MiguelDecimal128
# SPDX-License-Identifier: MIT

# Runs the Rosetta conformance DIFF against .NET 11's System.Numerics.Decimal128.
# This is a sibling tool, NOT part of the port's test suite: it is excluded from
# Decimal128.slnx. Uses the `dotnet` on PATH; set DOTNET11 to use another one.
set -euo pipefail

DOTNET11="${DOTNET11:-dotnet}"
if ! "$DOTNET11" --list-sdks 2>/dev/null | grep -q '^11\.'; then
  echo "error: no .NET 11 SDK found for $DOTNET11" >&2
  exit 1
fi

cd "$(dirname "$0")"
exec "$DOTNET11" run -c Release -- "$@"
