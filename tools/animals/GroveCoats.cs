using System;

// Stable per-family choices: 0 always means the palette in the signed file.
// A coat changes anatomical markings as well as its base colours. Any manual
// overrides live in PetLook, leaving clothing and the signed source untouched.
internal sealed class GroveCoat
{
    internal readonly string Zh,En;
    readonly int[] tones;
    internal int this[int k]{get{return tones[k];}}
    internal int Inner{get{return tones[6];}}
    internal int Edge{get{return tones[7];}}

    GroveCoat(string zh,string en,params int[] rgb){
        Zh=zh;En=en;tones=rgb;
        for(int i=0;i<tones.Length;i++)tones[i]|=unchecked((int)0xff000000);
    }

#if PAW_PORTABLE || PAW_NATIVE_SCENE
    static readonly GroveCoat[,] coats=new GroveCoat[Enum.GetValues<GroveKind>().Length,2];
#else
    static readonly GroveCoat[,] coats=new GroveCoat[Enum.GetValues(typeof(GroveKind)).Length,2];
#endif
    static void Set(GroveKind species,GroveCoat first,GroveCoat second){
        coats[(int)species,0]=first;
        coats[(int)species,1]=second;
    }

    static GroveCoat(){
        // Coat, chest, markings, iris, feet, tail or wings, inner ear, edge.
        Set(GroveKind.Squirrel,
            new GroveCoat("赤褐夏毛","Red summer",0xbd5527,0xfff0ce,0x71381b,0x733616,0x74351d,0x7d381c,0xf38b63,0x6d3926),
            new GroveCoat("银灰冬毛","Silver winter",0x8d8e95,0xfff6e4,0x4a4446,0x573226,0x705143,0xf4ecd6,0xb87560,0x4d4241));
        Set(GroveKind.Hedgehog,
            new GroveCoat("盐胡椒色","Salt and pepper",0xad8d72,0xffead1,0x4e3c33,0x6b412c,0x674635,0x513a31,0xdb9981,0x533d31),
            new GroveCoat("沙漠面罩","Desert mask",0xebca94,0xfff0cc,0x44352d,0x644827,0x855639,0x755138,0xd99d77,0x624433));
        Set(GroveKind.Owl,
            new GroveCoat("灰色型","Gray morph",0x959490,0xfdf4db,0x473f3b,0xffd04e,0xd89542,0x585555,0xaaa29d,0x3f3732),
            new GroveCoat("赤色型","Red morph",0xae4c24,0xffe3b4,0x612f1e,0xfbc649,0xe7a94a,0x863e28,0xf2965f,0x4f281e));
        Set(GroveKind.Capybara,
            new GroveCoat("赤棕粗毛","Russet",0xac6237,0xf7ce93,0x653a28,0x58341c,0x6e392a,0x60362b,0x9c5c3a,0x5b3022),
            new GroveCoat("橄榄褐","Olive brown",0x8a7950,0xe5cd98,0x544631,0x634226,0x544531,0x514330,0x81603f,0x483c29));
        Set(GroveKind.Panda,
            new GroveCoat("秦岭棕白","Qinling brown",0xfff1d6,0xfff8ed,0x855136,0x743e28,0x653926,0x8c6147,0x855438,0x623b2e),
            new GroveCoat("白化浅色","Albino",0xfff8ee,0xfffdf6,0xebdac9,0xd66c64,0xe9d9d0,0xf1e4da,0xfac4b2,0x9c7972));
        Set(GroveKind.Koala,
            new GroveCoat("北方浅灰","Northern gray",0xb2b5b8,0xfffcf0,0x746f6d,0x46362e,0x6b7079,0xe0dfdb,0xf5b498,0x565255),
            new GroveCoat("南方灰褐","Southern brown",0x756356,0xfbeed8,0x46372f,0x725335,0x50453e,0xf4e5d4,0xc1836c,0x493e36));
        Set(GroveKind.Deer,
            new GroveCoat("夏毛白斑","Summer spots",0xb95c2a,0xfff2ce,0xfff8e2,0x703715,0x553420,0xfff5e1,0xdd9668,0x6b341f),
            new GroveCoat("灰褐冬毛","Winter coat",0x80705e,0xe0cfaa,0x4b3933,0x684122,0x49403d,0xeadcb9,0xb19170,0x48382c));
        Set(GroveKind.Otter,
            new GroveCoat("小爪浅喉","Small-clawed",0x865536,0xf4dbb4,0x5c352a,0x824826,0x693927,0x62402d,0xcf8e68,0x4d3027),
            new GroveCoat("斑颈","Spotted-necked",0x47332d,0xf7e5c6,0x67412c,0x815132,0x37241e,0x392720,0xa06e58,0x34242a));
        Set(GroveKind.Bat,
            new GroveCoat("白斑蝠","Spotted bat",0x2d283d,0xf6ebdd,0xfff7e7,0xbc873f,0x815250,0x554760,0xf1ab9a,0x251f2b),
            new GroveCoat("红毛蝠","Eastern red",0xb34d22,0xfde6bf,0xf5c594,0x9c5431,0x642623,0x754338,0xd9836c,0x582921));
        Set(GroveKind.Axolotl,
            new GroveCoat("野生斑点","Wild type",0x707046,0xe3d795,0x3e381e,0xd4b157,0x837550,0x58412c,0x9e3e40,0x3e3223),
            new GroveCoat("金色白化","Golden albino",0xf4b62d,0xfff5bf,0xfff1a9,0xc65044,0xffb654,0xffe287,0xfb724e,0xa46021));
        Set(GroveKind.Turtle,
            new GroveCoat("红耳龟","Red-eared",0x668846,0xf7dfa0,0x354c32,0xd2ab4a,0x466a3c,0xb9c55f,0xde5234,0x2d4834),
            new GroveCoat("锦龟","Painted",0x324d44,0xf7cb71,0x1b302e,0xd4a435,0x233d32,0xe44d29,0xe04f25,0x172d29));
        Set(GroveKind.Firefly,
            new GroveCoat("黄缘黑翅","Yellow-edged",0x252432,0xffdf72,0xffd257,0xd0ea66,0x55402b,0xa88630,0xe29c33,0x1d1f27),
            new GroveCoat("红胸黑翅","Red thorax",0x1b2736,0xe4ef89,0xe64b27,0xb1e169,0x47362a,0x282131,0xe44928,0x1a1425));
        Set(GroveKind.Lion,
            new GroveCoat("深色鬃毛","Dark mane",0xd39445,0xfde7be,0x42281f,0xae6d25,0x915228,0x573523,0xe18863,0x572f22),
            new GroveCoat("白狮","White lion",0xfff1d4,0xfffff8,0xe0c291,0x69999e,0xe2c29f,0xddba92,0xe9aa98,0x937959));
        Set(GroveKind.Tiger,
            new GroveCoat("白虎","White tiger",0xf6f3ea,0xfffdf3,0x292534,0x5aaebc,0xfffdf7,0x41343b,0xeeabae,0x463c46),
            new GroveCoat("金虎","Golden tiger",0xf8b657,0xfff5df,0xb45722,0x7f9b49,0xfff5dc,0xad5227,0xf69e78,0x8c461e));
        Set(GroveKind.Elephant,
            new GroveCoat("岩灰褶纹","Slate gray",0x868280,0xd5cabe,0x544e4d,0x694523,0x7c777b,0x5c5656,0xb98e86,0x4e494b),
            new GroveCoat("粉斑亚洲象","Mottled Asian",0x76707a,0xdbb9a5,0xf3ad99,0x9c5a36,0xa58280,0x594c58,0xc68b8a,0x473c49));
        Set(GroveKind.Giraffe,
            new GroveCoat("网纹","Reticulated",0xffe4ae,0xfff1cd,0x974022,0x743c19,0x583426,0x55362a,0xe8a76e,0x673923),
            new GroveCoat("马赛叶斑","Masai",0xefbd6c,0xfde9b1,0x60321d,0x8b521c,0x452e20,0x4a2e21,0xdc9354,0x512b1d));
        Set(GroveKind.Sheep,
            new GroveCoat("雅各布羊","Jacob",0xf7edd6,0xfff4dd,0x342c30,0x946125,0x382e2c,0x433835,0xd2887e,0x493c38),
            new GroveCoat("萨福克羊","Suffolk",0x302932,0xf4e6c9,0x191722,0xcf9141,0x292430,0x2d2631,0x5e4d50,0x31262f));
        Set(GroveKind.Cow,
            new GroveCoat("荷斯坦黑白","Holstein",0xf9f7ec,0xfffbee,0x20212a,0x614020,0x393033,0x17161f,0xf598a3,0x443339),
            new GroveCoat("爱尔夏红白","Ayrshire",0xfff5e3,0xfff9ee,0x984525,0x885229,0x804532,0x713a26,0xee947c,0x6e3827));
        Set(GroveKind.Pig,
            new GroveCoat("汉普夏白带","Hampshire",0x292735,0xfdf1db,0x191720,0x956238,0x342631,0x241f2b,0xc38c8d,0x241b28),
            new GroveCoat("皮特兰斑","Piétrain",0xefb3aa,0xfde7d3,0x423238,0x884a35,0x5f4440,0xd5907f,0xee9687,0x723e3e));
        Set(GroveKind.Monkey,
            new GroveCoat("白面卷尾猴","Capuchin",0x30282a,0xfff0cb,0x181720,0x824126,0x33292a,0x282125,0xecc395,0x332427),
            new GroveCoat("松鼠猴","Squirrel monkey",0x9c8e49,0xfff2d9,0x33252a,0x764021,0xf59935,0x2f2b26,0xf3ae67,0x493730));
        Set(GroveKind.Beaver,
            new GroveCoat("栗色深背","Chestnut",0xa35326,0xf4c68f,0x61371e,0x70381c,0x5e3520,0x562d22,0xc5734f,0x592818),
            new GroveCoat("黑褐浅颊","Black brown",0x423536,0xdcae83,0x281f26,0xa0532c,0x36232b,0x241b24,0xa06b59,0x302029));
        Set(GroveKind.Skunk,
            new GroveCoat("双白条","Striped",0x211d2a,0xfff9ec,0x100e17,0xb77b38,0x271e2d,0xfffcf0,0xad7673,0x1e1823),
            new GroveCoat("斑点臭鼬","Spotted",0x382b2d,0xfff1ce,0x1b1620,0x945126,0x291f20,0xfff0c9,0xc07b63,0x211820));
        Set(GroveKind.Woodpecker,
            new GroveCoat("绒啄木鸟","Downy",0x252230,0xfdfaf1,0x272532,0x925e2c,0x87848a,0x232333,0xc34231,0x221e2c),
            new GroveCoat("红头啄木鸟","Red-headed",0x232338,0xfff7e8,0x313044,0x895123,0x8c8b95,0x222335,0xc23233,0x2a1c2c));
        Set(GroveKind.Peacock,
            new GroveCoat("白孔雀","White",0xf4f4f0,0xffffff,0xbacbd6,0x637789,0xc1934c,0xe8edee,0xe3ded0,0x7b8891),
            new GroveCoat("蓝白花","Pied",0x075894,0xfdfcf2,0x123469,0xb5772e,0xae8745,0x1d9990,0x5e96a4,0x193a5c));
        Set(GroveKind.Seal,
            new GroveCoat("斑海豹","Spotted seal",0xa5a49b,0xf9f2dc,0x423e43,0x785835,0x716a64,0x574f4b,0xc2aca0,0x483f3e),
            new GroveCoat("竖琴海豹","Harp seal",0xe6e7e5,0xfffbf5,0x414048,0x885c35,0x929baa,0x4c515c,0xb0a0a2,0x444955));
        Set(GroveKind.Shark,
            new GroveCoat("虎鲨","Tiger shark",0x7b887e,0xf8f0d8,0x35423d,0xbd9337,0x687672,0x3d4e50,0x808480,0x344749),
            new GroveCoat("鲸鲨","Whale shark",0x305674,0xf1e6c8,0xfff1cf,0x835835,0x325776,0x39587a,0xb1cbd2,0x1e384e));
        Set(GroveKind.Octopus,
            new GroveCoat("蓝环","Blue rings",0xd5a357,0xf9ddb0,0x295dbe,0x253045,0xc69850,0x426abd,0xefc77f,0x724932),
            new GroveCoat("斑马纹","Zebra bands",0x5d3730,0xf9eacb,0xfff7dd,0xefa146,0x743432,0xf5e8c8,0xe69b71,0x39212b));
        Set(GroveKind.Jellyfish,
            new GroveCoat("海月四叶","Moon jelly",0xa3cdea,0xe9fafb,0xca7ab5,0x494c79,0x98bccb,0xd8f9f6,0xf093d2,0x527596),
            new GroveCoat("紫纹水母","Purple-striped",0xe8d9ed,0xfff4e4,0x893b8d,0x71325c,0x90468f,0xc697e7,0xf9cade,0x733970));
        Set(GroveKind.Pangolin,
            new GroveCoat("黑腹穿山甲","Black belly",0xa57645,0x35282a,0x563521,0x724722,0x4e392e,0x603c29,0xba8761,0x4a3121),
            new GroveCoat("金棕鳞缘","Golden rims",0x895737,0xfce6b5,0x48291f,0x8a532b,0x63361e,0xd09846,0xe8a15d,0x4b2b20));
        Set(GroveKind.Sloth,
            new GroveCoat("白喉树懒","Pale throat",0x89775b,0xfef2d0,0x3f3027,0x774128,0x463932,0x795740,0xe6aa78,0x483328),
            new GroveCoat("褐喉树懒","Brown throat",0xb49368,0xecc996,0x4c3022,0x7e4c2c,0x54352a,0x603929,0xd3915b,0x4e3222));
        Set(GroveKind.Platypus,
            new GroveCoat("巧克力浅腹","Cocoa belly",0x864926,0xfadda5,0x494044,0x754a38,0x765945,0x683a22,0xa86341,0x4e3022),
            new GroveCoat("深褐眼斑","Eye patches",0x462d26,0xfff3d6,0x252734,0x815133,0x504141,0x39242c,0x9e654f,0x2f1d24));
        Set(GroveKind.Alpaca,
            new GroveCoat("黑白花","Pinto",0xfff7e9,0xfffff8,0x30282b,0x774a31,0x34262b,0x272329,0xf19f97,0x4b3838),
            new GroveCoat("玫瑰灰白脸","Rose gray",0xa48178,0xfff6eb,0x643d3a,0x6b432a,0x543832,0xecdbcc,0xe29488,0x583c39));
        Set(GroveKind.Kangaroo,
            new GroveCoat("东部灰袋鼠","Eastern gray",0x96918c,0xeee8d6,0x4f4943,0x684330,0x534a46,0x4d4748,0xe4ac96,0x504546),
            new GroveCoat("红大袋鼠","Red kangaroo",0xc15e2c,0xfff0d1,0x402820,0x854924,0x653420,0xb95b29,0xe6936c,0x612e25));
        Set(GroveKind.Hermit,
            new GroveCoat("电蓝环腿","Electric blue",0x233c60,0xfbf0d2,0x14212c,0x79c7d9,0x109de5,0xdb9d57,0xe0a475,0x252a3e),
            new GroveCoat("草莓白点","Strawberry",0xde3934,0xfff8d7,0xac4a29,0x283135,0xef5537,0xf4a667,0xff8863,0x792924));
        Set(GroveKind.Chameleon,
            new GroveCoat("豹纹变色龙","Panther",0x3ec6bd,0xfff09c,0xdd4b35,0xfaa735,0x36a78b,0xe55731,0x52b65d,0x284f51),
            new GroveCoat("高冠变色龙","Veiled",0x368c44,0xf7e46a,0x18603a,0xf0c536,0x71ad44,0xa2ca4f,0x96cd36,0x1f502f));
        Set(GroveKind.Mantis,
            new GroveCoat("枯叶螳螂","Dead leaf",0xa16837,0xf1c577,0x5c321a,0x9f5a23,0xb78246,0x7a4028,0xe99249,0x512c1c),
            new GroveCoat("兰花螳螂","Orchid",0xfff3e9,0xfffdf9,0xdc7c9b,0xb04b75,0xf799b9,0xc65476,0xf8c2d6,0xa64761));
    }

    internal static GroveCoat Get(Creature a,int n){
        return a==null||n<1||n>2?null:coats[(int)a.Guest,n-1];
    }

    internal static PetLook Select(PetLook source,int choice){
        var result=source;
        result.Variety=(byte)choice;
        result.Print=PrintType.Natural;
        for(int k=0;k<6;k++)result[k]=0;
        result[8]=0;
        return result;
    }
}

internal sealed partial class Cat
{
    // This runs on the single frontmost material of a pixel. Evaluating the
    // pattern here keeps markings underneath eyes, props, hats and necklaces.
    int CoatMark(V q,int id,int c){
        GroveKind kind=animal.Guest;
        if(kind<=GroveKind.Otter)return ForestMark(q,id,c);
        if(kind<=GroveKind.Giraffe)return CoastMark(q,id,c);
        if(kind<=GroveKind.Peacock)return PastureMark(q,id,c);
        return c;
    }
}
