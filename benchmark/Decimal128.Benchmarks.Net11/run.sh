#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 MiguelDecimal128
# SPDX-License-Identifier: MIT

# Runs the port-vs-System.Numerics.Decimal128 benchmark under the .NET 11 preview SDK.
# The repo's default `dotnet` is SDK 10 (Homebrew) and CANNOT target net11.0, so this
# pins the isolated preview SDK. It lives at ~/dotnet/11.0-preview with a ~/dotnet/current
# symlink, so bumping to a newer preview only needs the symlink repointed.
set -euo pipefail

DOTNET11="${DOTNET11:-$HOME/dotnet/current/dotnet}"
if [[ ! -x "$DOTNET11" ]]; then
  echo "error: .NET 11 SDK not found at $DOTNET11" >&2
  echo "install it with:  dotnet-install.sh --channel 11.0 --quality daily --install-dir \$HOME/dotnet/11.0-preview" >&2
  echo "then:  ln -snf 11.0-preview \$HOME/dotnet/current" >&2
  exit 1
fi

export DOTNET_ROOT="$(dirname "$DOTNET11")"
cd "$(dirname "$0")"

# `./run.sh validate`      -> parse-check operands only
# `./run.sh filter '*Mul*'` -> subset by BenchmarkDotNet glob
# `./run.sh`               -> full matrix
if [[ "${1:-}" == "validate" ]]; then
  exec "$DOTNET11" run -c Release -- validate
fi
exec "$DOTNET11" run -c Release -- "$@"
