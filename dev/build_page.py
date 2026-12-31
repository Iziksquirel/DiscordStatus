# Usage: python3 -I build_page.py <Epitaph.exe>. Assembles status_page.asm and writes ../DiscordStatus/StatusPageCode.cs.
import struct,subprocess,sys
from os.path import dirname,abspath,join
here=dirname(abspath(__file__)); out='/tmp/status_page.bin'
subprocess.check_call(['nasm','-f','bin',join(here,'status_page.asm'),'-o',out])
b=open(out,'rb').read(); d=open(sys.argv[1],'rb').read()
rd=lambda a,n:d[a-0x140001000+0x400:][:n]                     # all addresses are in the code section, client 0.1.825a
TEXT=0x140716570
sites=[('pressed',0x1406B90EE,8),('input',0x1406BA5BA,29),('confirm',0x1406BAB5B,20),('sound',0x1406B79E0,77),('panel',0x1406C99D0,57),('details',0x1406C9CA2,81),
       ('hint',0x1406A5D00,192),('rows',0x1406A5DA0,320),('window',0x1406A5EE2,158),('help',0x1406A69FE+9,60),('symbol',0x140716070,53),('text',TEXT,182),
       ('alloc',0x140C30D30,16),('row',0x1407DE920,48),('finish',0x140761680,48),('screen',0x14062C350,48),('draw',0x1407FAAE0,48)]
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
