package main

func (p *Parser) parseSwitch() Stmt {
	p.expect(TokKeyword, "switch")
	p.expect(TokLParen, "")
	s := Switch{Scrutinee: p.parseExpr()}
	p.expect(TokRParen, "")
	p.expect(TokLBrace, "")

	for {
		p.expect(TokKeyword, "case")
		pattern := p.parsePattern()
		p.expect(TokArrow, "")
		body := []Stmt{p.parseStmt()}
		for !p.is(TokRBrace, "") && !p.is(TokPipe, "") {
			body = append(body, p.parseStmt())
		}
		s.Branches = append(s.Branches, SwitchBranch{Pattern: pattern, Body: seq(body)})
		if !p.accept(TokPipe, "") {
			break
		}
	}
	p.expect(TokRBrace, "")
	p.accept(TokSemi, "")
	return s
}

func (p *Parser) parsePattern() Pattern {
	p.enter()
	defer p.leave()
	head := p.parsePatternPrimary()
	if p.accept(TokBinop, ":") {
		return consPattern(head, p.parsePattern())
	}
	return head
}

func (p *Parser) parsePatternPrimary() Pattern {
	t := p.next()
	switch t.Kind {
	case TokWildcard:
		return WildcardPattern{}
	case TokIdent:
		var inner Pattern = WildcardPattern{}
		if p.accept(TokAt, "") {
			inner = p.parsePattern()
		}
		return BindPattern{Name: t.Text, Inner: inner}
	case TokConst, TokCharacter:
		return IntegerPattern{Value: p.integerLiteral(t)}
	case TokBinop:
		if t.Text == "-" {
			return IntegerPattern{Value: p.integerLiteral(t)}
		}
	case TokString:
		return StringPattern{Value: t.Text}
	case TokHash:
		name := p.expect(TokIdent, "")
		switch name.Text {
		case "int", "string", "array", "sexp":
			return TypePattern{Name: name.Text}
		default:
			p.fail(name, "unknown pattern type %q", name.Text)
		}
	case TokConstructor:
		var args []Pattern
		if p.accept(TokLParen, "") {
			args = parseItems(p, TokRParen, false, p.parsePattern)
		}
		return SExpressionPattern{Name: t.Text, Arguments: args}
	case TokLBracket:
		return ArrayPattern{Elements: parseItems(p, TokRBracket, true, p.parsePattern)}
	case TokLBrace:
		if p.accept(TokRBrace, "") {
			return SExpressionPattern{Name: "nil"}
		}
		return p.parseListPattern()
	case TokLParen:
		pattern := p.parsePattern()
		p.expect(TokRParen, "")
		return pattern
	}
	p.fail(t, "expected pattern, got %s", t)
	return nil
}

func (p *Parser) parseListPattern() Pattern {
	p.enter()
	defer p.leave()
	head := p.parsePattern()
	if p.accept(TokRBrace, "") {
		return consPattern(head, SExpressionPattern{Name: "nil"})
	}
	p.expect(TokComma, "")
	return consPattern(head, p.parseListPattern())
}

func consPattern(head, tail Pattern) Pattern {
	return SExpressionPattern{Name: "cons", Arguments: []Pattern{head, tail}}
}
