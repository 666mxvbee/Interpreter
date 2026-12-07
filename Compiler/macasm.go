package main

import (
	"fmt"
	"strings"
)

type darwinAssembly struct {
	strings.Builder
	labels   map[string]string
	literals []string
	pool     map[string]int
}

func EncodeDarwinARM64Assembly(code []Instr) (string, error) {
	if err := validateArity(len(code)); err != nil {
		return "", fmt.Errorf("program too long: %w", err)
	}
	a := &darwinAssembly{labels: make(map[string]string), pool: make(map[string]int)}
	for pc, in := range code {
		if err := validateInstruction(in); err != nil {
			return "", fmt.Errorf("instruction %d: %w", pc, err)
		}
		if in.Op == "LABEL" {
			name := in.Arg.(string)
			if _, exists := a.labels[name]; exists {
				return "", fmt.Errorf("instruction %d: duplicate label %s", pc, name)
			}
			a.labels[name] = fmt.Sprintf("Lsm_label_%d", pc)
		}
	}
	a.WriteString(".text\n.globl _main\n.p2align 2\n_main:\n")
	a.WriteString("\tstp x29, x30, [sp, #-32]!\n\tmov x29, sp\n")
	a.call("init")
	for pc, in := range code {
		if err := a.instruction(pc, in); err != nil {
			return "", fmt.Errorf("instruction %d: %w", pc, err)
		}
	}
	a.call("finish")
	a.WriteString("\tmov w0, #0\n\tldp x29, x30, [sp], #32\n\tret\n")
	a.writeLiterals()
	return a.String(), nil
}

func (a *darwinAssembly) call(name string) {
	fmt.Fprintf(a, "\tbl _sm_%s\n", name)
}

func (a *darwinAssembly) intArg(index, value int) {
	bits := uint32(value)
	fmt.Fprintf(a, "\tmovz w%d, #%d\n", index, bits&0xffff)
	if high := bits >> 16; high != 0 {
		fmt.Fprintf(a, "\tmovk w%d, #%d, lsl #16\n", index, high)
	}
}

func (a *darwinAssembly) stringArg(s string) {
	id, ok := a.pool[s]
	if !ok {
		id = len(a.literals)
		a.pool[s] = id
		a.literals = append(a.literals, s)
	}
	fmt.Fprintf(a, "\tadrp x0, Lsm_data_%d@PAGE\n\tadd x0, x0, Lsm_data_%d@PAGEOFF\n", id, id)
}

func (a *darwinAssembly) nameArg(name string) error {
	if strings.IndexByte(name, 0) >= 0 {
		return fmt.Errorf("name %q contains a NUL byte", name)
	}
	a.stringArg(name)
	return nil
}

func (a *darwinAssembly) writeLiterals() {
	if len(a.literals) == 0 {
		return
	}
	a.WriteString(".section __TEXT,__const\n")
	for id, s := range a.literals {
		fmt.Fprintf(a, "Lsm_data_%d:\n", id)
		for i := 0; i < len(s); i++ {
			if i%16 == 0 {
				a.WriteString("\t.byte ")
			} else {
				a.WriteString(", ")
			}
			fmt.Fprintf(a, "%d", s[i])
			if i%16 == 15 || i == len(s)-1 {
				a.WriteByte('\n')
			}
		}
		a.WriteString("\t.byte 0\n")
	}
}

func (a *darwinAssembly) branch(pc int, op, name string) error {
	target, ok := a.labels[name]
	if !ok {
		return fmt.Errorf("unknown label %s", name)
	}
	if op == "JMP" {
		fmt.Fprintf(a, "\tb %s\n", target)
		return nil
	}
	a.call("popint")
	skip := "cbnz"
	if op == "JNZ" {
		skip = "cbz"
	}
	fmt.Fprintf(a, "\t%s w0, Lsm_next_%d\n\tb %s\nLsm_next_%d:\n", skip, pc, target, pc)
	return nil
}

func (a *darwinAssembly) arithmetic(op string) {
	a.call("popint")
	a.WriteString("\tstr w0, [sp, #16]\n")
	a.call("popint")
	a.WriteString("\tldr w1, [sp, #16]\n")
	switch op {
	case "+":
		a.WriteString("\tadd w0, w0, w1\n")
	case "-":
		a.WriteString("\tsub w0, w0, w1\n")
	case "*":
		a.WriteString("\tmul w0, w0, w1\n")
	}
	a.call("const")
}

func (a *darwinAssembly) instruction(pc int, in Instr) error {
	if in.Op == "LABEL" {
		fmt.Fprintf(a, "%s:\n", a.labels[in.Arg.(string)])
		return nil
	}
	a.intArg(0, pc)
	a.call("pc")
	switch in.Op {
	case "JMP", "JZ", "JNZ":
		return a.branch(pc, in.Op, in.Arg.(string))
	case "CONST", "ARRAY":
		a.intArg(0, in.Arg.(int))
	case "STRING":
		s := in.Arg.(string)
		if err := validateArity(len(s)); err != nil {
			return fmt.Errorf("string literal too long: %w", err)
		}
		a.stringArg(s)
		a.intArg(1, len(s))
	case "SEXP":
		args := in.Arg.([]any)
		if err := a.nameArg(args[0].(string)); err != nil {
			return err
		}
		a.intArg(1, args[1].(int))
	case "LD", "ST":
		if err := a.nameArg(in.Arg.(string)); err != nil {
			return err
		}
		if in.Op == "LD" {
			a.call("load")
		} else {
			a.call("store")
		}
		return nil
	case "BINOP":
		op := in.Arg.(string)
		if op == "+" || op == "-" || op == "*" {
			a.arithmetic(op)
			return nil
		}
		a.stringArg(op)
	case "PATT":
		check, err := parsePatternCheck(in.Arg)
		if err != nil {
			return err
		}
		if check.kind == "tag" {
			if err := a.nameArg(check.name); err != nil {
				return err
			}
			a.intArg(1, check.length)
			a.call("testtag")
		} else {
			a.stringArg(check.kind)
			a.call("test")
		}
		return nil
	case "READ", "WRITE", "DUP", "DROP", "MF", "SCOPE", "ENTER", "LEAVE", "LENGTH", "ELEM", "SET":
	default:
		return fmt.Errorf("unsupported native instruction %q", in.Op)
	}
	a.call(strings.ToLower(in.Op))
	return nil
}
