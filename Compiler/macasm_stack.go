package main

import "fmt"

const arm64RegisterCount = 8

type arm64Stack struct {
	depth, spilled int
}

func (g *arm64Generator) spillUntil(count int) {
	for g.stack.spilled < count {
		reg := g.stack.spilled % arm64RegisterCount
		fmt.Fprintf(&g.body, "\tstr x%d, [sp, #-16]!\n", reg)
		g.stack.spilled++
	}
}

func (g *arm64Generator) pushRegister() int {
	reg := g.stack.depth % arm64RegisterCount
	g.stack.depth++
	g.spillUntil(g.stack.depth - arm64RegisterCount)
	return reg
}

func (g *arm64Generator) popRegister() int {
	g.stack.depth--
	reg := g.stack.depth % arm64RegisterCount
	if g.stack.depth < g.stack.spilled {
		fmt.Fprintf(&g.body, "\tldr x%d, [sp], #16\n", reg)
		g.stack.spilled--
	}
	return reg
}

type arm64Expr struct {
	op            string
	arg, ershov   int
	first, second *arm64Expr
	reverse       bool
}

func (g *arm64Generator) combine(op string) error {
	n := len(g.pending)
	if n < 2 {
		g.flushExpressions()
		if g.stack.depth < 2 {
			return fmt.Errorf("BINOP requires two values")
		}
		g.emitBinary(op, false)
		return nil
	}
	first, second := g.pending[n-2], g.pending[n-1]
	reverse := second.ershov > first.ershov
	if reverse {
		first, second = second, first
	}
	g.pending[n-2] = &arm64Expr{
		op:      op,
		first:   first,
		second:  second,
		reverse: reverse,
		ershov:  ershovNumber(first.ershov, second.ershov),
	}
	g.pending[n-1] = nil
	g.pending = g.pending[:n-1]
	return nil
}

func ershovNumber(left, right int) int {
	if left == right {
		return left + 1
	}
	if left > right {
		return left
	}
	return right
}

func (g *arm64Generator) flushExpressions() {
	type visit struct {
		expr     *arm64Expr
		expanded bool
	}
	work := make([]visit, 0, 16)
	for i, root := range g.pending {
		work = append(work, visit{expr: root})
		for len(work) > 0 {
			last := len(work) - 1
			expr := work[last].expr
			if expr.first != nil && !work[last].expanded {
				work[last].expanded = true
				work = append(work, visit{expr: expr.second}, visit{expr: expr.first})
				continue
			}
			work = work[:last]
			g.emitExpr(expr)
		}
		g.pending[i] = nil
	}
	g.pending = g.pending[:0]
}

func (g *arm64Generator) emitExpr(expr *arm64Expr) {
	switch expr.op {
	case "CONST":
		reg := g.pushRegister()
		arm64Immediate(&g.body, fmt.Sprintf("x%d", reg), uint64(uint32(expr.arg))<<1|1)
	case "LD":
		reg := g.pushRegister()
		fmt.Fprintf(&g.body, "\tldr x%d, %s\n", reg, arm64LocalAddress(&g.body, expr.arg))
	default:
		g.emitBinary(expr.op, expr.reverse)
	}
}

func (g *arm64Generator) emitBinary(op string, reverse bool) {
	right := g.popRegister()
	left := g.popRegister()
	dst := g.pushRegister()
	if reverse {
		left, right = right, left
	}
	b := &g.body
	fmt.Fprintf(b, "\tand x8, x%d, x%d\n\ttbnz x8, #0, 1f\n\tbl _rt_bad_integer\n1:\n", left, right)
	fmt.Fprintf(b, "\tlsr x%d, x%d, #1\n\tlsr x%d, x%d, #1\n", left, left, right, right)
	fmt.Fprintf(b, "\t%s w%d, w%d, w%d\n", op, dst, left, right)
	fmt.Fprintf(b, "\tlsl x%d, x%d, #1\n\torr x%d, x%d, #1\n", dst, dst, dst, dst)
}
