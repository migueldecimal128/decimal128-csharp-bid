// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// ASCII byte constants used by the parse, print and codec text paths. The names
// (ascii_*) are the same in every port, so the case-sensitive A/a distinction
// survives. Powers of ten are not here: every power is read through the
// pow10_128_dw0/pow10_128_dw1 dword surface of the Primitive tables.
//
//     0 1 2 3 4 5 6 7 8 9 A B C D E F
// 2  SP ! " # $ % & ' ( ) * + , - . /
// 3   0 1 2 3 4 5 6 7 8 9 : ; < = > ?
// 4   @ A B C D E F G H I J K L M N O
// 5   P Q R S T U V W X Y Z [ \ ] ^ _
// 6   ` a b c d e f g h i j k l m n o
// 7   p q r s t u v w x y z { | } ~ DEL

namespace Decimal128.Internal;

internal static class D128Constants
{
    internal const byte ascii_minus = 0x2D;
    internal const byte ascii_plus = 0x2B;
    internal const byte ascii_dot = 0x2E;
    internal const byte ascii_underbar = 0x5F;
    internal const byte ascii_lParen = 0x28;
    internal const byte ascii_rParen = 0x29;

    internal const byte ascii_0 = 0x30;
    internal const byte ascii_1 = 0x31;
    internal const byte ascii_2 = 0x32;
    internal const byte ascii_3 = 0x33;
    internal const byte ascii_4 = 0x34;
    internal const byte ascii_5 = 0x35;
    internal const byte ascii_6 = 0x36;
    internal const byte ascii_7 = 0x37;
    internal const byte ascii_8 = 0x38;
    internal const byte ascii_9 = 0x39;

    internal const byte ascii_E = 0x45;
    internal const byte ascii_N = 0x4E;
    internal const byte ascii_S = 0x53;

    internal const byte ascii_a = 0x61;
    internal const byte ascii_e = 0x65;
    internal const byte ascii_f = 0x66;
    internal const byte ascii_i = 0x69;
    internal const byte ascii_n = 0x6E;
    internal const byte ascii_q = 0x71;
    internal const byte ascii_s = 0x73;
    internal const byte ascii_t = 0x74;
    internal const byte ascii_y = 0x79;
}
