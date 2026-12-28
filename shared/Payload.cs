using System.Collections.Generic;
namespace Z3 {
 internal static class Payload {
    internal const string Url="https://github.com/bol-van/zapret2/releases/download/v1.0.9/zapret2-v1.0.9.zip";
    internal const string Digest="E0C9BCC6044E285717BAB15A2D32F9CB2EA1C266F51BCEA03277D6509E47789F";
    internal static readonly Dictionary<string,string> Files=new Dictionary<string,string> {
        {"winws2.exe","9F03A077DDF22CC5704176BD5C2BCBF54246F83BF3F04D001301F91E2408ED2D"},
        {"cygwin1.dll","103104A52E5293CE418944725DF19E2BF81AD9269B9A120D71D39028E821499B"},
        {"WinDivert.dll","16ABD6A029E65557C6A309BEA7B13BF81FFF4E193567582E1CDDBF6719F323E0"},
        {"WinDivert64.sys","8DA085332782708D8767BCACE5327A6EC7283C17CFB85E40B03CD2323A90DDC2"},
        {"zapret-lib.lua","E5A0E83CA363F8DF8FF8E7460FA1DC5E3B4A930932BE1048593A9465FFFBD944"},
        {"zapret-antidpi.lua","89F7185D50F9313FD0678EE71EDFEE96B1D5A88925226067824EE0396F2D9BEE"}
    };
 }
}
