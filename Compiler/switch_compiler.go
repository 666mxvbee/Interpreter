package main

import (
	"fmt"
	"strconv"
)

func (c *Compiler) compileSwitch(node Switch, next string) {
	if len(node.Branches) == 0 {
		panic(compileError{fmt.Errorf("switch requires at least one branch")})
	}
	c.expr(node.Scrutinee)
	for _, branch := range node.Branches {
		candidate := patternCompiler{Compiler: c, mismatch: c.newLabel("case_miss")}
		c.emit("SCOPE", nil)
		c.emit("DUP", nil)
		c.emit("ST", "_")
		candidate.check(branch.Pattern, "_")
		for _, binding := range candidate.bindings {
			c.emit("LD", binding.slot)
			c.emit("ST", binding.name)
		}
		c.emit("ENTER", nil)
		c.emit("DROP", nil)
		leave := c.newLabel("case_leave")
		if c.stmt(branch.Body, leave) {
			c.emit("LABEL", leave)
		}
		c.emit("LEAVE", nil)
		c.emit("JMP", next)
		c.emit("LABEL", candidate.mismatch)
		c.emit("LEAVE", nil)
	}
	c.emit("MF", nil)
}

type patternBinding struct{ name, slot string }

type patternCompiler struct {
	*Compiler
	mismatch string
	slots    int
	bindings []patternBinding
}

func (p *patternCompiler) check(pattern Pattern, slot string) {
	p.enter()
	defer p.leave()
	switch node := pattern.(type) {
	case WildcardPattern:
	case BindPattern:
		p.check(node.Inner, slot)
		p.bindings = append(p.bindings, patternBinding{name: node.Name, slot: slot})
	case IntegerPattern:
		p.requireShape(slot, "int")
		p.emit("LD", slot)
		p.emit("CONST", node.Value)
		p.requireEqual()
	case StringPattern:
		p.requireShape(slot, "string")
		p.emit("LD", slot)
		p.emit("STRING", node.Value)
		p.requireEqual()
	case TypePattern:
		p.requireShape(slot, node.Name)
	case ArrayPattern:
		p.requireShape(slot, "array")
		p.emit("LD", slot)
		p.emit("LENGTH", nil)
		p.emit("CONST", len(node.Elements))
		p.requireEqual()
		p.checkElements(slot, node.Elements)
	case SExpressionPattern:
		p.requireShape(slot, newTagCheck(node.Name, len(node.Arguments)))
		p.checkElements(slot, node.Arguments)
	default:
		panic(compileError{fmt.Errorf("unsupported pattern type %T", pattern)})
	}
}

func (p *patternCompiler) requireShape(slot string, shape any) {
	p.emit("LD", slot)
	p.emit("PATT", shape)
	p.emit("JZ", p.mismatch)
}

func (p *patternCompiler) requireEqual() {
	p.emit("BINOP", "==")
	p.emit("JZ", p.mismatch)
}

func (p *patternCompiler) checkElements(slot string, elements []Pattern) {
	for i, element := range elements {
		if _, wildcard := element.(WildcardPattern); wildcard {
			continue
		}
		child := "_" + strconv.Itoa(p.slots)
		p.slots++
		p.emit("LD", slot)
		p.emit("CONST", i)
		p.emit("ELEM", nil)
		p.emit("ST", child)
		p.check(element, child)
	}
}
