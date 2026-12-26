# Usage: python3 -I build_page.py <Epitaph.exe>. Assembles status_page.asm and writes ../DiscordStatus/StatusPageCode.cs.
import struct,subprocess,sys
from os.path import dirname,abspath,join
here=dirname(abspath(__file__)); out='/tmp/status_page.bin'
subprocess.check_call(['nasm','-f','bin',join(here,'status_page.asm'),'-o',out])
b=open(out,'rb').read(); d=open(sys.argv[1],'rb').read()
rd=lambda a,n:d[a-0x140001000+0x400:][:n]                     # all addresses are in the code section, client 0.1.825a
TEXT=0x140703D60
sites=[('pressed',0x1406A5B5E,8),('input',0x1406A702A,29),('confirm',0x1406A75CB,20),('sound',0x1406A4450,77),('panel',0x1406B6420,57),('details',0x1406B66F2,81),
       ('hint',0x140692B00,192),('rows',0x140692BA0,320),('window',0x140692CE2,158),('help',0x1406937FE+9,60),('symbol',0x140703980,53),('text',TEXT,182),
       ('alloc',0x140C0EBC0,16),('row',0x1407EC800,48),('finish',0x14074EE70,48),('screen',0x1406127F0,48),('draw',0x1407F4C70,48)]
hx=lambda x:', '.join(f'0x{c:02X}' for c in x)
rows=lambda x,p,n=24:(',\n'+p).join(hx(x[i:i+n]) for i in range(0,len(x),n))
s='''namespace DiscordStatus;

// Written by dev/build_page.py from dev/status_page.asm. Do not edit.
internal static class StatusPageCode
{
    /// <summary>The blocks. Starts with the offsets of input, panel, hint and the table.</summary>
    public static readonly byte[] Code =
    [
        %s
    ];

    /// <summary>What the game's code must look like, by distance from its function that draws a text.</summary>
    public static readonly (int At, byte[] Code)[] Expected =
    [
%s
    ];
}
'''%(rows(b,' '*8),'\n'.join(f'        // {k}\n        ({"-" if a<TEXT else ""}0x{abs(a-TEXT):X},\n        [\n            {rows(rd(a,n)," "*12)}\n        ]),' for k,a,n in sites))
open(join(here,'../DiscordStatus/StatusPageCode.cs'),'w').write(s); print(len(b),struct.unpack('<4I',b[:16]))
