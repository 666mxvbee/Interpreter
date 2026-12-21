package main

import (
	"fmt"
	"strings"
)

type arm64Generator struct {
	body, literals strings.Builder
	scopes         []map[string]int
	slots          int
	initializing   bool
	pending        []*arm64Expr
	stack          arm64Stack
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
	g.flushExpressions()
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

func (g *arm64Generator) local(name string, store bool) (int, error) {
	for i := len(g.scopes) - 1; i >= 0; i-- {
		if slot, ok := g.scopes[i][name]; ok {
			return slot, nil
		}
		if g.initializing && store {
			break
		}
	}
	if !store || (!g.initializing && len(g.scopes) > 1) {
		return 0, fmt.Errorf("undefined variable %q", name)
	}
	slot := g.slots
	g.slots++
	g.scopes[len(g.scopes)-1][name] = slot
	return slot, nil
}

func (g *arm64Generator) emit(pc int, in Instr) error {
	b := &g.body
	switch in.Op {
	case "CONST":
		g.pending = append(g.pending, &arm64Expr{op: "CONST", arg: in.Arg.(int), ershov: 1})
		return nil
	case "LD":
		slot, err := g.local(in.Arg.(string), false)
		if err != nil {
			return err
		}
		g.pending = append(g.pending, &arm64Expr{op: "LD", arg: slot, ershov: 1})
		return nil
	case "BINOP":
		mnemonic := map[string]string{"+": "add", "*": "mul", "-": "sub"}[in.Arg.(string)]
		if mnemonic == "" {
			return fmt.Errorf("--asm does not support operator %q", in.Arg)
		}
		return g.combine(mnemonic)
	}

	g.flushExpressions()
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
	case "READ":
		g.spillUntil(g.stack.depth)
		b.WriteString("\tbl _rt_read\n")
	case "STRING":
		g.spillUntil(g.stack.depth)
		text := in.Arg.(string)
		fmt.Fprintf(&g.literals, "Lstr%d:\n", pc)
		for i := 0; i < len(text); i++ {
			fmt.Fprintf(&g.literals, "\t.byte %d\n", text[i])
		}
		g.literals.WriteString("\t.byte 0\n")
		fmt.Fprintf(b, "\tadrp x0, Lstr%d@PAGE\n\tadd x0, x0, Lstr%d@PAGEOFF\n", pc, pc)
		arm64Immediate(b, "x1", uint64(len(text)))
		b.WriteString("\tbl _rt_string\n")
	case "ST", "WRITE", "LENGTH":
		if g.stack.depth == 0 {
			return fmt.Errorf("%s requires a value", in.Op)
		}
		reg := g.popRegister()
		if in.Op == "ST" {
			slot, err := g.local(in.Arg.(string), true)
			if err != nil {
				return err
			}
			fmt.Fprintf(b, "\tstr x%d, %s\n", reg, arm64LocalAddress(b, slot))
			return nil
		}
		g.spillUntil(g.stack.depth)
		if reg != 0 {
			fmt.Fprintf(b, "\tmov x0, x%d\n", reg)
		}
		if in.Op == "WRITE" {
			b.WriteString("\tbl _rt_write\n")
			return nil
		}
		b.WriteString("\tbl _rt_length\n")
	default:
		return fmt.Errorf("--asm does not support %s", in.Op)
	}
	if reg := g.pushRegister(); reg != 0 {
		fmt.Fprintf(b, "\tmov x%d, x0\n", reg)
	}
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
