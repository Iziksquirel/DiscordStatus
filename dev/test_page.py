# Runs the game's own Status screen code with the blocks put in (Unicorn). Usage: python3 test_page.py <Epitaph.exe>
import sys,struct,re,itertools
from os.path import dirname,abspath,join
from unicorn import *; from unicorn.x86_const import *
h=dirname(abspath(__file__)); d=open(sys.argv[1],'rb').read()
src=open(join(h,'../DiscordStatus/StatusPage.cs')).read(); gen=open(join(h,'../DiscordStatus/StatusPageCode.cs')).read()
blob=bytearray(int(x,16) for x in re.findall(r'0x([0-9A-F]{2})\b',gen[:gen.index('What the game')]))
T=[int(x,0) for x in re.findall(r'0x[0-9A-F]+|\b0\b',src[src.index('long[] Table'):].split('];')[0])]
P=[(int(a),int(b,16)) for a,b in re.findall(r'\((\d), 0x([0-9A-F]+)\)',src)]
assert len(T)==14 and len(P)==3
NOTES,CAVE,HEAP,MENU,STK,OUT=0x20000000,0x13F000000,0x30000000,0x40000000,0x50000000,0x60000000
off=struct.unpack('<4I',blob[:16])
for i,a in enumerate(T): struct.pack_into('<Q',blob,off[3]+8*i,a or NOTES)
R={n[11:]:v for n,v in globals().items() if n.startswith('UC_X86_REG_')}
def f32(x): return struct.unpack('<f',struct.pack('<I',x&0xffffffff))[0]
class G:
    def __init__(s,patched=True):
        u=s.u=Uc(UC_ARCH_X86,UC_MODE_64); s.heap=HEAP; s.live={}; s.sounds=[]; s.stop=set(); s.log=[]; s.fail=False
        u.mem_map(0x140000000,0x4200000)
        for v,r,n in ((0x1000,0x400,0x1544000),(0x1545000,0x1544400,0x2b3ce00),(0x4082000,0x4081200,0x53400)): u.mem_write(0x140000000+v,d[r:r+n])
        for a in (NOTES,CAVE,HEAP,MENU,STK,OUT): u.mem_map(a,0x100000)
        if patched:
            u.mem_write(CAVE,bytes(blob))
            for b,a in P:
                assert a//8==(a+4)//8
                u.mem_write(a,b'\xe9'+struct.pack('<i',CAVE+off[b]-(a+5)))
        u.mem_write(0x141545990,struct.pack('<QQ',0x140000100,0x140000200))      # GetProcessHeap, HeapFree
        s.b(0x5384,6); s.w(0x51BA,2); s.d(0x34F8,0xffffffff); s.d(0x4FE4,0x5A); s.w(0x51E4,0); s.w(0x51E6,2)
        u.hook_add(UC_HOOK_CODE,s.hook)
    def b(s,o,v): s.u.mem_write(MENU+o,bytes([v]))
    def w(s,o,v): s.u.mem_write(MENU+o,struct.pack('<H',v))
    def d(s,o,v): s.u.mem_write(MENU+o,struct.pack('<I',v))
    def q(s,a): return struct.unpack('<Q',s.u.mem_read(a,8))[0]
    def reg(s,r,v=None): return s.u.reg_read(R[r]) if v is None else s.u.reg_write(R[r],v)
    def xmm(s,n): return s.u.reg_read(R['XMM%d'%n])&(1<<128)-1
    def ret(s,rax=None):
        sp=s.reg('RSP'); assert sp%16==8,'stack not aligned'
        s.u.mem_write(sp+8,b'\xdd'*32)                                             # the callee may use its shadow space
        s.reg('RIP',s.q(sp)); s.reg('RSP',sp+8)
        for r in ('RCX','RDX','R8','R9','R10','R11'): s.reg(r,0xDEAD0000DEAD)
        for i in range(6): s.u.reg_write(R['XMM%d'%i],0xABABABABABABABABABABABAB)
        s.reg('RAX',0xDEAD if rax is None else rax)
    def alloc(s,n): a=s.heap; s.heap+=(n+31)&~15; s.live[a]=n; s.u.mem_write(a,b'\xcc'*n); return a
    def arg(s,i): return s.q(s.reg('RSP')+8+8*i)
    def hook(s,u,a,n,_):
        if a in s.stop: s.at=a; u.emu_stop()
        elif a==0x140C30D30:
            if s.fail: s.ret(0)
            else: s.ret(s.alloc(s.reg('R8')))
        elif a==0x140000100: s.ret(1)
        elif a==0x140000200: del s.live[s.reg('R8')]; s.ret(1)
        elif a==0x1406B79E0: s.sounds.append(s.reg('RDX')&0xffffffff); s.ret()
        elif a in (0x140716070,0x140716570):                                       # draw a text
            t=bytes(u.mem_read(s.arg(5),s.arg(6))).decode()
            s.log.append(('text',s.reg('RCX'),s.reg('RDX'),s.reg('R8')&0xffffffff,f32(s.xmm(3)),f32(s.arg(4)),t,s.arg(7)&0xffffffff if a==0x140716570 else None)); s.ret()
        elif a==0x1407FAAE0:                                                       # draw a window
            p,c=s.reg('RCX'),s.reg('RDX'); e=[]
            for i in range(c):
                x=bytearray(u.mem_read(p+0x78*i,0x78)); cap,q,l=struct.unpack('<3Q',x[:24]); x[8:16]=bytes(8); x[0x5B]=x[0x61]=0; x=re.sub(rb'.[\xf8-\xff]\x07P',b'????',bytes(x),flags=re.S)   # the game copies unused stack bytes along
                e.append((bytes(x),l,bytes(u.mem_read(q,min(l*4,2000))) if cap not in(0,2**64-1) and s.cmp else None))
            s.log.append(('window',s.reg('R8'),s.reg('R9'),f32(s.arg(4)),bytes(u.mem_read(s.arg(5),24)),s.arg(6)&0xffff,e)); s.ret()
    cmp=False
    def run(s,f,**r):
        keep={x:0x1111111100+i for i,x in enumerate(('RBX','RSI','RDI','R12','R13','R14','R15','RBP'))}
        for x,v in {**keep,**r}.items(): s.reg(x,v)
        s.u.reg_write(R['XMM6'],77)
        s.u.mem_write(STK+0x70000,b'\xcd'*0x10000)                                   # what earlier calls left on the stack
        s.reg('RSP',STK+0x80000-8); s.u.mem_write(STK+0x80000-8,struct.pack('<Q',0x140000300)); s.stop={0x140000300}; s.at=None; s.log=[]
        s.u.emu_start(f,0,count=3000000); assert s.at==0x140000300,hex(s.reg('RIP'))
        for x,v in keep.items(): assert s.reg(x)==v,x
        assert s.reg('RSP')==STK+0x80000 and s.u.reg_read(R['XMM6'])==77 and not s.live,s.live
        return s.log
    def notes(s): return bytes(s.u.mem_read(NOTES,6))
    def input(s,press=0,rep=None):                                                 # a frame of the open menu; the buttons the game goes on with
        s.sounds=[]; s.reg('RDI',MENU); s.reg('R12',press); s.reg('R15',press if rep is None else rep); s.reg('RSP',STK+0x30000); s.reg('RBP',STK+0x40000); s.reg('RBX',5); s.reg('RSI',6); s.reg('R13',7); s.reg('R14',8)
        s.stop={0x1406BA5C3,0x1406BA5D7}; s.at=None; s.u.emu_start(0x1406BA5BA,0,count=999)
        assert s.at and [s.reg(x) for x in('RBX','RSI','R13','R14','RSP','RDI')]==[5,6,7,8,STK+0x30000,MENU]
        assert s.at==(0x1406BA5D7 if s.u.mem_read(MENU+0x5358,1)[0] else 0x1406BA5C3)
        return s.reg('R12'),s.reg('R15'),s.sounds
    def draw(s,page=6): return s.run(0x1406C99D0,RCX=MENU,RDX=OUT,R8=OUT+0x4000,R9=page)
cases=0
def eq(a,b):
    global cases
    cases+=1; assert a==b,(a,b)
UP,RIGHT,DOWN,LEFT,TRI,CIR,X,SQ=0x1000,0x2000,0x4000,0x8000,0x10,0x20,0x40,0x80
# the game's own window as a yardstick: its help texts use the same window with two rows
g=G(False); g.cmp=True; own=g.draw(); eq([x[0] for x in own],['text','text','window']); eq(own[0][6],'△'); eq(own[1][6],'button: view status.')
# closed: the same two texts and window, and one more line of hint
g=G(); g.cmp=True; mine=g.draw(); eq(mine[2:],own)
eq(mine[:2],[own[0][:5]+(408.0,'□',None),own[1][:5]+(408.0,'button: Discord sharing.',0x808080)])
# opening is refused where the game would refuse a confirm
for f,v in ((0x5358,1),(0x51F4,1),(0x5209,1),(0x34F8,3),(0x5384,5),(0x5384,0xff),(0x5384,7)):
    g=G(); g.b(f,v); eq(g.input(SQ),(SQ,SQ,[])); eq(g.notes()[0],0)
# every button is left alone while the page is closed
for k in range(16):
    if 1<<k!=SQ: g=G(); eq(g.input(1<<k),(1<<k,1<<k,[])); eq(g.notes()[:5],bytes(5))
A=['Discord Status: Everywhere','Discord Status: Only Areas','Discord Status: Only Root Towns']
def want(c,sh,ar,ch):
    r=[]
    for i,t in enumerate((A[sh],'Show Area Name: '+('Off','On')[ar],'Show Character: '+('Off','On')[ch])):
        r.append(('text',OUT,OUT+0x4000,0x5A,67.0,368.0+20*i,t,0x20A0A0 if i==c else 0x808080))
        if i==c: r.append(('text',OUT,OUT+0x4000,0x5A,53.0,368.0+20*i,'>',0x20A0A0))
    return r
g=G(); g.u.mem_write(NOTES,bytes([0,2,0,0,1])); eq(g.input(SQ),(0,0,[0x12])); eq(g.notes(),bytes([1,0,0,0,1,0]))
eq(g.input(0),(0,0,[])); L=g.draw(); eq(L[:-1],want(0,0,0,1)); eq(g.notes()[5],1)
# against a model, with every button
import random; rnd=random.Random(1); c,v=0,[0,0,1]
for i in range(400):
    k=rnd.choice((UP,DOWN,LEFT,RIGHT,CIR,TRI,4,8,0,1,0x100)); rep=rnd.random()<.2 and k in(UP,DOWN)
    snd=[0x11] if k in(UP,DOWN) else [0x12] if k in(LEFT,RIGHT,CIR) else []
    if k in(UP,DOWN): c=(c+(1 if k==DOWN else -1))%3
    elif k in(LEFT,RIGHT,CIR):
        if c: v[c]^=1
        else: v[0]=(v[0]+(-1 if k==LEFT else 1))%3
    eq(g.input(0 if rep else k,k),(0,0,snd)); eq(g.notes()[:5],bytes([1,c,*v]))
    if i%20==0: eq(g.draw()[:-1],want(c,*v))
for k in (X,SQ):
    g.u.mem_write(NOTES,b'\1'); eq(g.input(k),(0,0,[0x13])); eq(g.notes()[0],0); eq(g.notes()[2:5],bytes(v))
eq(g.input(X),(X,X,[]))                                                             # the next press is the game's again
# the window: the game's, one row taller
g=G(); g.u.mem_write(NOTES,b'\1'); g.cmp=True; w=g.draw()[-1]; o=own[-1]; eq(w[:6],o[:6]); eq(len(w[6]),len(o[6]))
# the game's own three-row window, from its help text function
k=G(False); k.cmp=True; k.u.mem_write(OUT+0x8000,b'a')
def lines(u,a,n,_):                                                                 # stands in for the line wrapping
    u.mem_write(k.reg('RBP')-0x28,struct.pack('<3Q',0,OUT+0x9000,3)); k.reg('RIP',0x1406A6A07)
for i in range(3): k.u.mem_write(OUT+0x9000+24*i,struct.pack('<3Q',0,OUT+0x8000,1))
k.u.hook_add(UC_HOOK_CODE,lines,begin=0x1406A69BC,end=0x1406A69BC)
r=k.run(0x1406A6900,RCX=OUT,RDX=OUT+0x4000,R8=0x5A,R9=OUT+0x8000)
eq([x[5] for x in r[:3]],[368.0,388.0,408.0]); eq(w,r[-1])
# changes from outside close it, and it never shows on other screens
for f,v in ((0x51BA,1),(0x51BA,3),(0x5358,1)):
    g=G(); g.u.mem_write(NOTES,b'\1'); (g.w if f==0x51BA else g.b)(f,v)
    g.reg('RCX',MENU); g.reg('R9',6); g.reg('RSP',STK+0x30000); g.stop={0x1406C99D5}; g.u.emu_start(0x1406C99D0,0,count=99); eq(g.at,0x1406C99D5); eq(g.notes()[0],0)
g=G(); g.u.mem_write(NOTES,b'\1'); g.b(0x5384,3); eq(g.input(CIR),(CIR,CIR,[])); eq(g.notes()[0],0)
g=G(); g.b(0x5384,7); eq(g.draw(7),G(False).draw(7)); eq(g.notes()[5],0)
g=G(); g.u.mem_write(NOTES,b'\1\0\0\0\1\1'); g.b(0x5384,3); g2=G(False); g2.b(0x5384,3); eq(g.draw(6),g2.draw(6))   # a shop asks for the same box
g=G(); g.u.mem_write(NOTES,b'\1'); g.fail=True; eq([x[0] for x in g.draw()],['text']*4)                             # out of memory: no window, no crash
# Custom HUD's look: the open box is left to the plugin, which gets what it needs; closed, the game goes on as without the plugin
def view(g): return struct.unpack('<iIII',g.u.mem_read(NOTES+12,16))
for like,open_ in itertools.product((0,1),(0,1)):
    g=G(); g.u.mem_write(NOTES,bytes([open_,0,0,0,0,0,0,0,like])); g.d(0x5198,0x3fa00000); g.b(0x5379,1); L=g.draw(); eq(view(g),(1,0x3fa00000,1,0x5A))
    if open_: eq(L==[],like==1)
    else: eq([x[0] for x in L],['text']*4+['window'])
for f,v in ((0x5358,1),(0x5384,3)):
    g=G(); g.b(f,v); g.draw(); eq(view(g)[0],0)
print('checks passed:',cases)
