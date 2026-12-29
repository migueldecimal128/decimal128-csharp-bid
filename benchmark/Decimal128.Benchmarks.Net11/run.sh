#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 MiguelDecimal128
# SPDX-License-Identifier: MIT

# Runs the port-vs-System.Numerics.Decimal128 benchmark under the .NET 11 SDK.
# Uses the `dotnet` on PATH; set DOTNET11 to use another one.
set -euo pipefail

DOTNET11="${DOTNET11:-dotnet}"
if ! "$DOTNET11" --list-sdks 2>/dev/null | grep -q '^11\.'; then
  echo "error: no .NET 11 SDK found for $DOTNET11" >&2
  exit 1
fi

cd "$(dirname "$0")"

# `./run.sh validate`      -> parse-check operands only
# `./run.sh filter '*Mul*'` -> subset by BenchmarkDotNet glob
# `./run.sh`               -> full matrix
if [[ "${1:-}" == "validate" ]]; then
  exec "$DOTNET11" run -c Release -- validate
fi
exec "$DOTNET11" run -c Release -- "$@"
