package main

import (
	"fmt"
	"strings"
)

type arm64Generator struct {
	body, literals strings.Builder
	scopes         []map[string]int
	slots, depth   int
	initializing   bool
}

func EncodeDarwinARM64Assembly(code []Instr) (string, error) {
	g := arm64Generator{scopes: []map[string]int{{}}}
	for pc, in := range code {
		if err := validateInstruction(in); err != nil {
			return "", fmt.Errorf("instruction %d: %w", pc, err)
		}
		if err := g.emit(pc, in); err != nil {
			return "", fmt.Errorf("instruction %d: %w", pc, err)
		}
	}
	if len(g.scopes) != 1 {
		return "", fmt.Errorf("unclosed local scope")
	}
	var asm strings.Builder
	asm.WriteString(".text\n.globl _main\n.p2align 2\n_main:\n")
	asm.WriteString("\tstp x29, x30, [sp, #-16]!\n\tmov x29, sp\n\tstr x19, [sp, #-16]!\n")
	if g.slots > 0 {
		arm64Immediate(&asm, "x9", (uint64(g.slots)*8+15)&^15)
		asm.WriteString("\tsub sp, sp, x9\n\tmov x19, sp\n")
	}
	asm.WriteString(g.body.String())
	asm.WriteString("\tbl _rt_finish\n\tsub sp, x29, #16\n\tldr x19, [sp], #16\n")
	asm.WriteString("\tldp x29, x30, [sp], #16\n\tmov w0, #0\n\tret\n")
	if g.literals.Len() != 0 {
		asm.WriteString(".section __TEXT,__const\n")
		asm.WriteString(g.literals.String())
	}
	return asm.String(), nil
}

func (g *arm64Generator) local(name string, store bool) (string, error) {
	for i := len(g.scopes) - 1; i >= 0; i-- {
		if slot, ok := g.scopes[i][name]; ok {
			return arm64LocalAddress(&g.body, slot), nil
		}
		if g.initializing && store {
			break
		}
	}
	if !store || (!g.initializing && len(g.scopes) > 1) {
		return "", fmt.Errorf("undefined variable %q", name)
	}
	slot := g.slots
	g.slots++
	g.scopes[len(g.scopes)-1][name] = slot
	return arm64LocalAddress(&g.body, slot), nil
}

func (g *arm64Generator) emit(pc int, in Instr) error {
	b := &g.body
	const pop = "\tldr x0, [sp], #16\n"
	switch in.Op {
	case "BLOCK":
		if g.initializing {
			return fmt.Errorf("expected ENTER before BLOCK")
		}
		g.scopes = append(g.scopes, map[string]int{})
		g.initializing = true
		return nil
	case "ENTER":
		if !g.initializing {
			return fmt.Errorf("ENTER requires a block")
		}
		g.initializing = false
		return nil
	case "LEAVE":
		if len(g.scopes) == 1 || g.initializing {
			return fmt.Errorf("LEAVE requires an active block")
		}
		g.scopes = g.scopes[:len(g.scopes)-1]
		return nil
	case "CONST":
		arm64Immediate(b, "x0", uint64(uint32(in.Arg.(int)))<<1|1)
	case "READ":
		b.WriteString("\tbl _rt_read\n")
	case "STRING":
		text := in.Arg.(string)
		fmt.Fprintf(&g.literals, "Lstr%d:\n", pc)
		for i := 0; i < len(text); i++ {
			fmt.Fprintf(&g.literals, "\t.byte %d\n", text[i])
		}
		g.literals.WriteString("\t.byte 0\n")
		fmt.Fprintf(b, "\tadrp x0, Lstr%d@PAGE\n\tadd x0, x0, Lstr%d@PAGEOFF\n", pc, pc)
		arm64Immediate(b, "x1", uint64(len(text)))
		b.WriteString("\tbl _rt_string\n")
	case "LD":
		addr, err := g.local(in.Arg.(string), false)
		if err != nil {
			return err
		}
		fmt.Fprintf(b, "\tldr x0, %s\n", addr)
	case "ST", "WRITE", "LENGTH":
		if g.depth == 0 {
			return fmt.Errorf("%s requires a value", in.Op)
		}
		b.WriteString(pop)
		g.depth--
		switch in.Op {
		case "ST":
			addr, err := g.local(in.Arg.(string), true)
			if err != nil {
				return err
			}
			fmt.Fprintf(b, "\tstr x0, %s\n", addr)
			return nil
		case "WRITE":
			b.WriteString("\tbl _rt_write\n")
			return nil
		case "LENGTH":
			b.WriteString("\tbl _rt_length\n")
		}
	case "BINOP":
		mnemonic := map[string]string{"+": "add", "*": "mul", "-": "sub"}[in.Arg.(string)]
		if mnemonic == "" {
			return fmt.Errorf("--asm does not support operator %q", in.Arg)
		}
		if g.depth < 2 {
			return fmt.Errorf("BINOP requires two values")
		}
		b.WriteString("\tldr x1, [sp], #16\n" + pop)
		b.WriteString("\tand x2, x0, x1\n\ttbnz x2, #0, 1f\n\tbl _rt_bad_integer\n1:\n")
		b.WriteString("\tlsr x0, x0, #1\n\tlsr x1, x1, #1\n")
		fmt.Fprintf(b, "\t%s w0, w0, w1\n\tlsl x0, x0, #1\n\torr x0, x0, #1\n", mnemonic)
		g.depth -= 2
	default:
		return fmt.Errorf("--asm does not support %s", in.Op)
	}
	b.WriteString("\tstr x0, [sp, #-16]!\n")
	g.depth++
	return nil
}

func arm64Immediate(asm *strings.Builder, register string, bits uint64) {
	fmt.Fprintf(asm, "\tmovz %s, #%d\n", register, bits&0xffff)
	for shift := 16; bits>>shift != 0; shift += 16 {
		fmt.Fprintf(asm, "\tmovk %s, #%d, lsl #%d\n", register, (bits>>shift)&0xffff, shift)
	}
}

func arm64LocalAddress(asm *strings.Builder, slot int) string {
	if slot < 4096 {
		return fmt.Sprintf("[x19, #%d]", slot*8)
	}
	arm64Immediate(asm, "x11", uint64(slot)*8)
	return "[x19, x11]"
}
