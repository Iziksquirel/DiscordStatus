; Discord sharing options on the game's Status screen. Assembled by build_page.py into DiscordStatus/StatusPageCode.cs.
; The plugin fills in the table at the end. All game addresses are for client 0.1.825a.
;   notes +0  1 while the options are open        notes +1  the chosen line (0 to 2)
;   notes +2  share: 0 everywhere, 1 only areas, 2 only root towns
;   notes +3  area name shown                     notes +4  character shown
;   notes +5  1 while the Status screen is being drawn
bits 64
default rel
PAGE    equ 0x5384                      ; 6 = Status
OPENING equ 0x51BA                      ; 2 = the menu is open, neither opening nor closing
SCALE   equ 0x5198                      ; the menu scale and the screen's shape
WIDE    equ 0x5379
ALPHA   equ 0x4FE4                      ; how visible the menu is
N_LIKE  equ 8                           ; 1 = the plugin draws the box itself, in Custom HUD's look
N_DRAWN equ 12                          ; goes up with every frame that the Status screen is open, without details
N_VIEW  equ 16                          ; menu scale, shape and alpha
DETAILS equ 0x5358                      ; an item's details are open

        dd input, panel, hint, table - $$       ; offsets for the plugin
        align 16
; A frame of an open menu. rdi = menu, r12d = buttons pressed now, r15d = the same with repeats.
input:  mov rax, [notes]
        cmp byte [rdi+PAGE], 6
        jne .shut
        cmp byte [rdi+DETAILS], 0
        jne .shut
        cmp byte [rax], 0
        jne .open
        test r12b, r12b                 ; square is 80h
        jns .game
        cmp dword [rdi+0x34F8], -1      ; the same checks as the game makes before it takes a confirm
        jne .game
        cmp byte [rdi+0x51F4], 0
        jne .game
        cmp byte [rdi+0x5209], 0
        jne .game
        mov word [rax], 1
        mov edx, 0x12
        jmp .sound
.shut:  mov byte [rax], 0
        jmp .game

.open:  test r12b, 0xC0                 ; cross or square closes
        jz .move
        mov byte [rax], 0
        mov edx, 0x13
        jmp .sound
.move:  movzx ecx, byte [rax+1]
        test r15d, 0x4000
        jz .up
        inc ecx
        cmp ecx, 3
        jb .moved
        xor ecx, ecx
        jmp .moved
.up:    test r15d, 0x1000
        jz .change
        dec ecx
        jns .moved
        mov ecx, 2
.moved: mov [rax+1], cl
        mov edx, 0x11
        jmp .sound
.change: test r12d, 0xA020              ; circle, left or right changes the line
        jz .none
        test ecx, ecx
        jnz .switch
        movzx ecx, byte [rax+2]
        test r12d, 0x8000
        jz .next
        dec ecx
        jns .share
        mov ecx, 2
        jmp .share
.next:  inc ecx
        cmp ecx, 3
        jb .share
        xor ecx, ecx
.share: mov [rax+2], cl
        jmp .changed
.switch: xor byte [rax+rcx+2], 1
.changed: mov edx, 0x12
.sound: mov rcx, rdi
        call [sound]
.none:  xor r12d, r12d                  ; the screen itself sees no button
        xor r15d, r15d
.game:  cmp byte [rdi+DETAILS], 0
        jmp [input_back]

; The box at the bottom of a menu. rcx = menu, rdx and r8 = where to draw, r9b = page.
panel:  mov rax, [notes]
        mov byte [rax+5], 0
        cmp r9b, 6
        jne .game
        cmp byte [rcx+PAGE], 6
        jne .game
        cmp word [rcx+OPENING], 2
        jne .shut
        mov byte [rax+5], 1
        cmp byte [rcx+DETAILS], 0
        jne .shut
        mov r10d, [rcx+SCALE]
        mov [rax+N_VIEW], r10d
        movzx r10d, byte [rcx+WIDE]
        mov [rax+N_VIEW+4], r10d
        mov r10d, [rcx+ALPHA]
        mov [rax+N_VIEW+8], r10d
        inc dword [rax+N_DRAWN]
        cmp byte [rax], 0
        je .game
        cmp dword [rax+N_LIKE], 0
        jne .mine
        mov word [rcx+0x2C50], 7        ; as the game does with every text in this box
        mov dword [rcx+0x2C4C], 0
        jmp options
.mine:  ret
.shut:  mov byte [rax], 0
.game:  push rbp
        push r15
        push r14
        jmp [panel_back]

; "button: view status." rcx and rdx = where to draw, r8d = alpha
hint:   mov rax, [notes]
        cmp byte [rax+5], 0
        je .game
        push rsi
        push rdi
        push rbx
        sub rsp, 0x40
        mov rsi, rcx
        mov rdi, rdx
        mov ebx, r8d
        mov dword [rsp+0x20], __float32__(408.0)
        lea rax, [square]
        mov [rsp+0x28], rax
        mov qword [rsp+0x30], 3
        movss xmm3, [x_square]
        call [draw_symbol]
        mov dword [rsp+0x20], __float32__(408.0)
        lea rax, [hint_text]
        mov [rsp+0x28], rax
        mov qword [rsp+0x30], hint_text.end - hint_text
        mov dword [rsp+0x38], 0x808080
        movss xmm3, [x_hint]
        mov rcx, rsi
        mov rdx, rdi
        mov r8d, ebx
        call [draw_text]
        mov rcx, rsi
        mov rdx, rdi
        mov r8d, ebx
        add rsp, 0x40
        pop rbx
        pop rdi
        pop rsi
.game:  push rbp
        push r15
        push r14
        jmp [hint_back]

; Draws the three lines and a window behind them, the way the game draws its own help texts (0x1406A6900).
V       equ 0x40                        ; the window's parts and look
I       equ 0xC0                        ; walks over the parts
O       equ 0xF0                        ; the finished parts
M       equ 0x110                       ; screen size
options: push rbp
        push rsi
        push rdi
        push rbx
        push r12
        sub rsp, 0x140
        mov rsi, rdx
        mov rdi, r8
        mov ebx, [rcx+0x4FE4]           ; alpha
        xor ebp, ebp
.line:  mov r12, [notes]
        movzx eax, byte [r12+rbp+2]
        lea ecx, [rbp*2+1]              ; texts: 3 for the first line, 2 for the others
        test ebp, ebp
        cmovz ecx, ebp
        add eax, ecx
        shl eax, 5
        lea rcx, [texts]
        add rcx, rax
        movzx eax, byte [rcx]
        inc rcx
        mov [rsp+0x28], rcx
        mov [rsp+0x30], rax
        imul eax, ebp, 20
        add eax, 368
        cvtsi2ss xmm0, eax
        movss [rsp+0x20], xmm0
        mov dword [rsp+0x38], 0x808080
        cmp bpl, [r12+1]
        jne .text
        mov dword [rsp+0x38], 0x20A0A0  ; the chosen line is yellow and has a mark
.text:  movss xmm3, [x_text]
        call .draw
        cmp bpl, [r12+1]
        jne .after
        lea rcx, [mark]
        mov [rsp+0x28], rcx
        mov qword [rsp+0x30], 1
        movss xmm3, [x_mark]
        call .draw
.after: inc ebp
        cmp ebp, 3
        jb .line

        xor edx, edx
        mov r8d, 0xF00
        call [alloc]
        test rax, rax
        jz .end                         ; no window this frame
        mov [rsp+V+8], rax
        mov qword [rsp+V], 0x20
        xorps xmm0, xmm0
        movups [rsp+V+0x10], xmm0
        movups [rsp+V+0x20], xmm0
        movups [rsp+V+0x30], xmm0
        movups [rsp+V+0x50], xmm0
        movups [rsp+V+0x60], xmm0
        movups [rsp+V+0x68], xmm0
        movups xmm0, [place]
        movups [rsp+V+0x28], xmm0
        movups xmm0, [cells]
        movups [rsp+V+0x44], xmm0
        mov dword [rsp+V+0x40], 0
        mov dword [rsp+V+0x54], 0x12
        mov [rsp+V+0x5C], ebx
        mov word [rsp+V+0x6F], 0x8080
        mov byte [rsp+V+0x71], 0x80
        mov edx, 1
        xor r8d, r8d
        mov eax, 0x031D0602
        call .row
        mov edx, 3
        mov r8d, 3
        mov eax, 0x091D0108
        call .row
        mov edx, 2
        xor r8d, r8d
        mov eax, 0x051D0704
        call .row

        mov rax, [rsp+V+8]
        mov rcx, [rsp+V+0x10]
        mov qword [rsp+V+0x10], 0
        imul rdx, rcx, 0x78
        add rdx, rax
        mov [rsp+I], rax
        mov [rsp+I+8], rdx
        lea rax, [rsp+V]
        mov [rsp+I+0x10], rax
        mov [rsp+I+0x18], rcx
        mov qword [rsp+I+0x20], 0
        lea rcx, [rsp+O]
        lea rdx, [rsp+I]
        call [finish]
        cmp qword [rsp+O+0x10], 0
        je .free
        mov dword [rsp+0x20], __float32__(384.0)
        mov dword [rsp+0x28], __float32__(1.0)
        mov dword [rsp+0x30], 0x3F5B6DB7
        movss xmm3, [width]
        xorps xmm1, xmm1
        xorps xmm2, xmm2
        lea rcx, [rsp+M]
        call [screen]
        mov dword [rsp+0x20], __float32__(1.0)
        lea rax, [rsp+M]
        mov [rsp+0x28], rax
        mov word [rsp+0x30], 0xF2
        mov rcx, [rsp+O+8]
        mov rdx, [rsp+O+0x10]
        mov r8, rsi
        mov r9, rdi
        call [draw_window]
.free:  lea rbx, [rsp+O]
        call .drop
        lea rbx, [rsp+V]
        call .drop
.end:   add rsp, 0x140
        pop r12
        pop rbx
        pop rdi
        pop rsi
        pop rbp
        ret

; x in xmm3, the rest at [rsp+20h] of the caller. Leaves through the game's function.
.draw:  mov rcx, rsi
        mov rdx, rdi
        mov r8d, ebx
        jmp [draw_text]

; A kind of row: edx = its number, r8d = how often, eax = the pieces it is made of. The caller's [rsp+20h] and on are used.
.row:   mov [rsp+8+I], eax
        mov byte [rsp+8+I+4], 0xFF
        mov qword [rsp+8+0x20], 5
        lea rcx, [rsp+8+V]
        lea r9, [rsp+8+I]
        jmp [add_row]

; Frees a list of parts. rbx = the list (capacity, pointer, count)
.drop:  push rsi
        push rdi
        push r12
        sub rsp, 0x20
        mov rdi, [rbx+8]
        mov rsi, [rbx+0x10]
        mov r12, rdi
.part:  test rsi, rsi
        jz .list
        mov rax, [rdi]
        inc rax
        cmp rax, 1
        jbe .skip                       ; -1 or 0: nothing of its own
        mov rcx, [rdi+8]
        call .heap
.skip:  add rdi, 0x78
        dec rsi
        jmp .part
.list:  cmp qword [rbx], 0
        je .out
        mov rcx, r12
        call .heap
.out:   add rsp, 0x20
        pop r12
        pop rdi
        pop rsi
        ret

.heap:  push rbx
        sub rsp, 0x20
        mov rbx, rcx
        mov rax, [heap]
        call [rax]
        mov rcx, rax
        xor edx, edx
        mov r8, rbx
        mov rax, [heap_free]
        call [rax]
        add rsp, 0x20
        pop rbx
        ret

        align 16
place:  dd 39.0, 354.0, 14.0, 16.0
cells:  dd 0xE, 0x10, 0, 0
width:  dd 512.0
x_mark: dd 53.0
x_text: dd 67.0
x_square: dd 131.0
x_hint: dd 154.0
square: db 0xE2, 0x96, 0xA1
hint_text: db "button: Discord sharing."
.end:
mark:   db ">"
%macro text 1
%%a:    db %%c - %%b
%%b:    db %1
%%c:    times 32 - ($ - %%a) db 0
%endmacro
        align 16
texts:  text "Discord Status: Everywhere"
        text "Discord Status: Only Areas"
        text "Discord Status: Only Root Towns"
        text "Show Area Name: Off"
        text "Show Area Name: On"
        text "Show Character: Off"
        text "Show Character: On"
        align 8
table:
notes:          dq 0
sound:          dq 0
input_back:     dq 0
panel_back:     dq 0
hint_back:      dq 0
draw_symbol:    dq 0
draw_text:      dq 0
alloc:          dq 0
add_row:        dq 0
finish:         dq 0
screen:         dq 0
draw_window:    dq 0
heap:           dq 0
heap_free:      dq 0
