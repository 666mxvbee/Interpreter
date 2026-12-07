package main

import (
	"fmt"
	"strings"
)

func EncodeDarwinARM64Assembly(code []Instr) (string, error) {
	var body strings.Builder
	locals := make(map[string]int)
	depth := 0
	const push = "\tstr w0, [sp, #-16]!\n"
	for pc, in := range code {
		if err := validateInstruction(in); err != nil {
			return "", fmt.Errorf("instruction %d: %w", pc, err)
		}
		switch in.Op {
		case "CONST":
			arm64Immediate(&body, "w0", uint64(uint32(in.Arg.(int))))
			body.WriteString(push)
			depth++
		case "LD":
			name := in.Arg.(string)
			slot, ok := locals[name]
			if !ok {
				return "", fmt.Errorf("instruction %d: undefined variable %q", pc, name)
			}
			address := arm64LocalAddress(&body, slot)
			fmt.Fprintf(&body, "\tldr w0, %s\n", address)
			body.WriteString(push)
			depth++
		case "ST":
			if depth == 0 {
				return "", fmt.Errorf("instruction %d: ST requires a value", pc)
			}
			name := in.Arg.(string)
			slot, ok := locals[name]
			if !ok {
				slot = len(locals)
				locals[name] = slot
			}
			body.WriteString("\tldr w0, [sp], #16\n")
			address := arm64LocalAddress(&body, slot)
			fmt.Fprintf(&body, "\tstr w0, %s\n", address)
			depth--
		case "BINOP":
			var mnemonic string
			switch in.Arg.(string) {
			case "+":
				mnemonic = "add"
			case "*":
				mnemonic = "mul"
			default:
				return "", fmt.Errorf("instruction %d: --asm does not support operator %q", pc, in.Arg)
			}
			if depth < 2 {
				return "", fmt.Errorf("instruction %d: BINOP requires two values", pc)
			}
			body.WriteString("\tldr w1, [sp], #16\n\tldr w0, [sp]\n")
			fmt.Fprintf(&body, "\t%s w0, w0, w1\n\tstr w0, [sp]\n", mnemonic)
			depth--
		default:
			return "", fmt.Errorf("instruction %d: --asm does not support %s", pc, in.Op)
		}
	}
	var asm strings.Builder
	asm.WriteString(".text\n.globl _main\n.p2align 2\n_main:\n\tmov x10, sp\n")
	frameBytes := (uint64(len(locals))*4 + 15) &^ 15
	if frameBytes != 0 {
		arm64Immediate(&asm, "x9", frameBytes)
		asm.WriteString("\tsub sp, sp, x9\n\tmov x9, sp\n")
	}
	asm.WriteString(body.String())
	asm.WriteString("\tmov sp, x10\n\tmov w0, #0\n\tret\n")
	return asm.String(), nil
}

func arm64Immediate(asm *strings.Builder, register string, bits uint64) {
	fmt.Fprintf(asm, "\tmovz %s, #%d\n", register, bits&0xffff)
	for shift := 16; bits>>shift != 0; shift += 16 {
		fmt.Fprintf(asm, "\tmovk %s, #%d, lsl #%d\n", register, (bits>>shift)&0xffff, shift)
	}
}

func arm64LocalAddress(asm *strings.Builder, slot int) string {
	if slot < 4096 {
		return fmt.Sprintf("[x9, #%d]", slot*4)
	}
	arm64Immediate(asm, "x11", uint64(slot)*4)
	return "[x9, x11]"
}
