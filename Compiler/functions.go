package main

import "fmt"

func (p *Parser) parseBlock() Stmt {
	p.enter()
	defer p.leave()
	p.expect(TokLBrace, "")
	var declarations []Declaration
	var initializers []Stmt
	for p.is(TokKeyword, "var") || p.is(TokKeyword, "fun") {
		if p.next().Text == "fun" {
			name := p.expect(TokIdent, "").Text
			p.expect(TokLParen, "")
			params := parseItems(p, TokRParen, true, func() string { return p.expect(TokIdent, "").Text })
			declarations = append(declarations, Declaration{Name: name, Parameters: params, Body: p.parseBlock()})
		} else {
			for {
				name := p.expect(TokIdent, "").Text
				declarations = append(declarations, Declaration{Name: name})
				if p.accept(TokAssign, "") {
					initializers = append(initializers, Assign{Name: name, Expr: p.parseExpr()})
				}
				if !p.accept(TokComma, "") {
					break
				}
			}
		}
		p.accept(TokSemi, "")
	}
	var statements []Stmt
	for i := len(initializers) - 1; i >= 0; i-- {
		statements = append(statements, initializers[i])
	}
	for !p.is(TokRBrace, "") {
		statements = append(statements, p.parseStmt())
	}
	if len(declarations) == 0 && len(statements) == 0 {
		p.fail(p.peek(), "expected statement")
	}
	p.expect(TokRBrace, "")
	if len(declarations) == 0 {
		return seq(statements)
	}
	var body Stmt = Skip{}
	if len(statements) > 0 {
		body = seq(statements)
	}
	return Block{Declarations: declarations, Body: body}
}

func (c *Compiler) block(block Block) {
	c.emit("BLOCK", nil)
	for _, decl := range block.Declarations {
		if decl.Body == nil {
			c.emit("CONST", 0)
		} else {
			entry, after, done := c.newLabel("function"), c.newLabel("after"), c.newLabel("return")
			c.emit("JMP", after)
			c.emit("LABEL", entry)
			c.functionDepth++
			if c.stmt(decl.Body, done) {
				c.emit("LABEL", done)
			}
			c.functionDepth--
			c.emit("RET", nil)
			c.emit("LABEL", after)
			c.emit("FUN", FunctionSpec{Label: entry, Parameters: append([]string{}, decl.Parameters...)})
		}
		c.emit("ST", decl.Name)
	}
	c.emit("ENTER", nil)
	end := c.newLabel("leave")
	if c.stmt(block.Body, end) {
		c.emit("LABEL", end)
	}
	c.emit("LEAVE", nil)
}

func (c *Compiler) call(call Call) {
	c.emit("LD", call.Name)
	for _, arg := range call.Arguments {
		c.expr(arg)
	}
	c.emit("CALL", len(call.Arguments))
}

type FunctionSpec struct {
	Label      string   `json:"label"`
	Parameters []string `json:"parameters"`
}

func (spec FunctionSpec) validate() error {
	if spec.Label == "" || spec.Parameters == nil {
		return fmt.Errorf("FUN requires a label and parameter list")
	}
	for _, name := range spec.Parameters {
		if name == "" {
			return fmt.Errorf("FUN requires non-empty parameter names")
		}
	}
	return nil
}
