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
    public const byte ascii_minus = 0x2D;
    public const byte ascii_plus = 0x2B;
    public const byte ascii_dot = 0x2E;
    public const byte ascii_underbar = 0x5F;
    public const byte ascii_lParen = 0x28;
    public const byte ascii_rParen = 0x29;

    public const byte ascii_0 = 0x30;
    public const byte ascii_1 = 0x31;
    public const byte ascii_2 = 0x32;
    public const byte ascii_3 = 0x33;
    public const byte ascii_4 = 0x34;
    public const byte ascii_5 = 0x35;
    public const byte ascii_6 = 0x36;
    public const byte ascii_7 = 0x37;
    public const byte ascii_8 = 0x38;
    public const byte ascii_9 = 0x39;

    public const byte ascii_E = 0x45;
    public const byte ascii_N = 0x4E;
    public const byte ascii_S = 0x53;

    public const byte ascii_a = 0x61;
    public const byte ascii_e = 0x65;
    public const byte ascii_f = 0x66;
    public const byte ascii_i = 0x69;
    public const byte ascii_n = 0x6E;
    public const byte ascii_q = 0x71;
    public const byte ascii_s = 0x73;
    public const byte ascii_t = 0x74;
    public const byte ascii_y = 0x79;
}
