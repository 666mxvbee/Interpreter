package main

import "fmt"

type variableScope struct {
	parent       *variableScope
	variables    map[string]Value
	initializing bool
	strict       bool
}

func newVariableScope(parent *variableScope) *variableScope {
	return &variableScope{
		parent:       parent,
		variables:    make(map[string]Value),
		initializing: parent != nil,
		strict:       parent != nil && parent.strict,
	}
}

func (scope *variableScope) bindingScope(name string) *variableScope {
	for scope.parent != nil {
		if _, ok := scope.variables[name]; ok {
			break
		}
		scope = scope.parent
	}
	return scope
}

func (scope *variableScope) store(name string, value Value) error {
	if !scope.initializing {
		strict := scope.strict
		scope = scope.bindingScope(name)
		if _, ok := scope.variables[name]; !ok && strict {
			return fmt.Errorf("variable %s is not defined", name)
		}
		if _, ok := scope.variables[name].(*FunctionSpec); ok {
			return fmt.Errorf("cannot assign to function %s", name)
		}
	}
	scope.variables[name] = value
	return nil
}

type patternCheck struct {
	kind   string
	name   string
	length int
}

func newTagCheck(name string, length int) map[string]any {
	return map[string]any{"tag": map[string]any{"name": name, "length": length}}
}

func parsePatternCheck(arg any) (patternCheck, error) {
	if kind, ok := arg.(string); ok {
		switch kind {
		case "int", "string", "array", "sexp":
			return patternCheck{kind: kind}, nil
		default:
			return patternCheck{}, fmt.Errorf("PATT: unknown type %q", kind)
		}
	}
	object, ok := arg.(map[string]any)
	if !ok || len(object) != 1 {
		return patternCheck{}, fmt.Errorf("PATT requires a type name or a tag descriptor")
	}
	tag, ok := object["tag"].(map[string]any)
	if !ok || len(tag) != 2 {
		return patternCheck{}, fmt.Errorf("PATT tag requires a name and a length")
	}
	name, ok := tag["name"].(string)
	if !ok || name == "" {
		return patternCheck{}, fmt.Errorf("PATT tag name must be a non-empty string")
	}
	length, ok := tag["length"].(int)
	if !ok || validateArity(length) != nil {
		return patternCheck{}, fmt.Errorf("PATT tag length must be an integer between 0 and %d", maxInteger)
	}
	return patternCheck{kind: "tag", name: name, length: length}, nil
}

func (check patternCheck) matches(value Value) bool {
	switch v := value.(type) {
	case IntegerValue:
		return check.kind == "int"
	case *StringValue:
		return check.kind == "string"
	case *ArrayValue:
		return check.kind == "array"
	case *SExpressionValue:
		return check.kind == "sexp" || (v != nil && check.kind == "tag" && v.Name == check.name && len(v.Arguments) == check.length)
	default:
		return false
	}
}
