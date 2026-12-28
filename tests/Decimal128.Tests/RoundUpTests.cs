// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Ported from Swift Tests/Decimal128Tests/TestRoundUp.swift. Exercises
// needsRoundUp across all five rounding directions x four residues x both signs
// x odd/even least-significant digit — i.e. the packed forMagnitude/ulpBias
// lookup tables.
public class RoundUpTests
{
    private sealed record TC(Round roundingDirection, Residue residue, int lsdw, bool sign, bool expectedRoundUp)
    {
        public override string ToString()
        {
            return roundingDirection + " residue:" + residue
                + " sign:" + sign + " lsb:" + lsdw + " expectedBias:" + expectedRoundUp;
        }
    }

    private static readonly TC[] roundingCases =
    {
            // roundTiesToEven
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_HALF, 0, false, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_HALF, 2, true, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_HALF, 5, false, true),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_HALF, 7, true, true),

            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_LT_HALF, 4, false, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_LT_HALF, 6, true, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_LT_HALF, 9, false, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_LT_HALF, 1, true, false),

            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_GT_HALF, 0, false, true),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_GT_HALF, 2, true, true),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_GT_HALF, 9, false, true),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_GT_HALF, 1, true, true),

            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_EXACT, 4, false, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_EXACT, 6, true, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_EXACT, 1, false, false),
            new TC(Round.ROUND_TIES_TO_EVEN, Residue.RESIDUE_EXACT, 3, true, false),

            // roundTiesToAway
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_HALF, 8, false, true),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_HALF, 0, true, true),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_HALF, 7, false, true),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_HALF, 9, true, true),

            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_LT_HALF, 2, false, false),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_LT_HALF, 4, true, false),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_LT_HALF, 1, false, false),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_LT_HALF, 3, true, false),

            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_GT_HALF, 6, false, true),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_GT_HALF, 8, true, true),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_GT_HALF, 1, false, true),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_GT_HALF, 3, true, true),

            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_EXACT, 2, false, false),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_EXACT, 4, true, false),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_EXACT, 3, false, false),
            new TC(Round.ROUND_TIES_TO_AWAY, Residue.RESIDUE_EXACT, 5, true, false),

            // roundTowardZero
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_HALF, 6, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_HALF, 8, true, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_HALF, 9, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_HALF, 1, true, false),

            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_LT_HALF, 0, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_LT_HALF, 2, true, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_LT_HALF, 3, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_LT_HALF, 5, true, false),

            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_GT_HALF, 4, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_GT_HALF, 6, true, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_GT_HALF, 3, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_GT_HALF, 5, true, false),

            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_EXACT, 8, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_EXACT, 0, true, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_EXACT, 5, false, false),
            new TC(Round.ROUND_TOWARD_ZERO, Residue.RESIDUE_EXACT, 7, true, false),

            // roundTowardPositive
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_HALF, 2, false, true),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_HALF, 4, true, false),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_HALF, 1, false, true),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_HALF, 3, true, false),

            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_LT_HALF, 6, false, true),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_LT_HALF, 8, true, false),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_LT_HALF, 5, false, true),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_LT_HALF, 7, true, false),

            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_GT_HALF, 0, false, true),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_GT_HALF, 0, true, false),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_GT_HALF, 5, false, true),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_GT_HALF, 7, true, false),

            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_EXACT, 0, false, false),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_EXACT, 0, true, false),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_EXACT, 7, false, false),
            new TC(Round.ROUND_TOWARD_POSITIVE, Residue.RESIDUE_EXACT, 9, true, false),

            // roundTowardNegative
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_HALF, 0, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_HALF, 0, true, true),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_HALF, 3, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_HALF, 5, true, true),

            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_LT_HALF, 0, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_LT_HALF, 0, true, true),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_LT_HALF, 7, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_LT_HALF, 9, true, true),

            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_GT_HALF, 0, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_GT_HALF, 0, true, true),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_GT_HALF, 7, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_GT_HALF, 9, true, true),

            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_EXACT, 0, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_EXACT, 0, true, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_EXACT, 9, false, false),
            new TC(Round.ROUND_TOWARD_NEGATIVE, Residue.RESIDUE_EXACT, 1, true, false),

            // roundAwayFromZero (GDAS round-up): up on any nonzero residue, either sign
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_LT_HALF, 0, false, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_LT_HALF, 3, true, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_LT_HALF, 5, false, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_LT_HALF, 8, true, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_HALF, 0, false, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_HALF, 3, true, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_HALF, 5, false, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_HALF, 8, true, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_GT_HALF, 0, false, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_GT_HALF, 3, true, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_GT_HALF, 5, false, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_GT_HALF, 8, true, true),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_EXACT, 0, false, false),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_EXACT, 3, true, false),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_EXACT, 5, false, false),
            new TC(Round.ROUND_AWAY_FROM_ZERO, Residue.RESIDUE_EXACT, 8, true, false)
    };

    [Fact]
    public void ulpBiasCase()
    {
        foreach (TC tc in roundingCases)
        {
            bool isOdd = (tc.lsdw & 1) != 0;
            bool observedRoundUp = needsRoundUp(tc.roundingDirection, tc.sign, isOdd, tc.residue);
            Check.Equal(tc.expectedRoundUp, observedRoundUp, tc.ToString());
        }
    }
}
