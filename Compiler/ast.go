package main

const (
	minInteger      = -2147483648
	maxInteger      = 2147483647
	maxNestingDepth = 512
)

type Expr interface{ isExpr() }

type Var struct{ Name string }
type Const struct{ Value int }
type Binop struct {
	Op          string
	Left, Right Expr
}

func (Var) isExpr()   {}
func (Const) isExpr() {}
func (Binop) isExpr() {}

type String struct{ Value string }
type Array struct{ Elements []Expr }
type Element struct{ Source, Index Expr }
type Length struct{ Source Expr }
type SExpression struct {
	Name      string
	Arguments []Expr
}

func (String) isExpr()      {}
func (Array) isExpr()       {}
func (Element) isExpr()     {}
func (Length) isExpr()      {}
func (SExpression) isExpr() {}

type Stmt interface{ isStmt() }

type Block struct {
	Declarations []Declaration
	Body         Stmt
}
type Declaration struct {
	Name       string
	Parameters []string
	Body       Stmt
}
type Call struct {
	Name      string
	Arguments []Expr
}
type Return struct{ Value Expr }

func (Block) isStmt()  {}
func (Call) isExpr()   {}
func (Call) isStmt()   {}
func (Return) isStmt() {}

type Read struct{ Name string }
type Write struct{ Expr Expr }
type Assign struct {
	Name string
	Expr Expr
}
type Seq struct {
	First, Second Stmt
}
type While struct {
	Cond Expr
	Body Stmt
}
type DoWhile struct {
	Body Stmt
	Cond Expr
}
type If struct {
	Cond Expr
	Then Stmt
	Else Stmt
}
type Skip struct{}
type Set struct{ Destination, Index, Value Expr }

func (Set) isStmt() {}

func (Read) isStmt()    {}
func (Write) isStmt()   {}
func (Assign) isStmt()  {}
func (Seq) isStmt()     {}
func (While) isStmt()   {}
func (DoWhile) isStmt() {}
func (If) isStmt()      {}
func (Skip) isStmt()    {}

type Switch struct {
	Scrutinee Expr
	Branches  []SwitchBranch
}

func (Switch) isStmt() {}

type SwitchBranch struct {
	Pattern Pattern
	Body    Stmt
}

type Pattern interface{ isPattern() }

type WildcardPattern struct{}
type BindPattern struct {
	Name  string
	Inner Pattern
}
type IntegerPattern struct{ Value int }
type StringPattern struct{ Value string }
type TypePattern struct{ Name string }
type ArrayPattern struct{ Elements []Pattern }
type SExpressionPattern struct {
	Name      string
	Arguments []Pattern
}

func (WildcardPattern) isPattern()    {}
func (BindPattern) isPattern()        {}
func (IntegerPattern) isPattern()     {}
func (StringPattern) isPattern()      {}
func (TypePattern) isPattern()        {}
func (ArrayPattern) isPattern()       {}
func (SExpressionPattern) isPattern() {}
