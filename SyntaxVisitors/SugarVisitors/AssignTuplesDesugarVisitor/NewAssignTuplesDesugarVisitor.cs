using AssignTupleDesugarAlgorithm;
using PascalABCCompiler.SyntaxTree;
using System.Collections.Generic;
using System.Linq;
using PascalABCCompiler.CoreUtils;

namespace SyntaxVisitors.SugarVisitors
{
    public class NewAssignTuplesDesugarVisitor : AssignTuplesDesugarVisitor
    {

        private readonly BindCollectLightSymInfo binder;

        private readonly GeneratedNamesManager generatedNamesManager;

    
        public static NewAssignTuplesDesugarVisitor Create(BindCollectLightSymInfo binder, GeneratedNamesManager generatedNamesManager)
        {
            return new NewAssignTuplesDesugarVisitor(binder, generatedNamesManager);
        }

        public NewAssignTuplesDesugarVisitor(BindCollectLightSymInfo binder, GeneratedNamesManager generatedNamesManager) : base(generatedNamesManager)
        {
            this.binder = binder;
            this.generatedNamesManager = generatedNamesManager;
        }

        List<statement> desugar(tuple_node tn, addressed_value_list vars)
        {
            var order = Assign.getAssignOrder(tn, vars, binder, generatedNamesManager);
            var assigns = new List<statement>();
            foreach (var a in order)
            {
                if (a.to is TempSymbol ts)
                {
                    var cur = new var_def_statement(ts.node as ident, a.from.node, tn.Parent.source_context);
                    assigns.Add(new var_statement(cur, tn.Parent.source_context));
                }
                else
                {
                    var cur = new assign(a.to.node as addressed_value, a.from.node, tn.Parent.source_context);
                    assigns.Add(cur);
                }
            }
            return assigns;
        }


        private List<statement> DesugarWithSavedIndices(tuple_node tuple, addressed_value_list targets,
            List<(indexer Target, int Position)> indices)
        {
            // Сначала вычисляем правую часть, затем сохраняем индексы до первой записи.
            var statements = new List<statement>();
            var values = new List<expression>();
            foreach (var value in tuple.el.expressions.Take(targets.variables.Count))
            {
                if (value is const_node)
                {
                    values.Add(value);
                    continue;
                }

                var name = generatedNamesManager.GenerateName("#tuple_value");
                statements.Add(new var_statement(new ident(name, value.source_context), value, value.source_context));
                values.Add(new ident(name, value.source_context));
            }

            SaveDependentIndices(indices, statements);
            for (int i = 0; i < values.Count; i++)
                statements.Add(new assign(targets.variables[i], values[i], tuple.Parent.source_context));
            return statements;
        }

        public override void visit(assign_tuple node)
        {
            if (node.expr is tuple_node tn)
            {
                var n = node.vars.variables.Count();
                if (n > tn.el.Count)
                    throw new SyntaxVisitorError("TOO_MANY_ELEMENTS_ON_LEFT_SIDE_OF_TUPLE_ASSIGNMENT", node.vars.variables[0]);

                var indices = FindDependentIndices(node.vars);
                var assigns = indices.Count == 0
                    ? desugar(tn, node.vars)
                    : DesugarWithSavedIndices(tn, node.vars, indices);
                ReplaceStatementUsingParent(node, assigns);
            }
            else
                base.visit(node);
        }
        
        public override void visit(assign_var_tuple node)
        {
            if (node.expr is tuple_node tn)
            {
                var n = node.idents.idents.Count();
                if (n > tn.el.Count)
                    throw new SyntaxVisitorError("TOO_MANY_ELEMENTS_ON_LEFT_SIDE_OF_TUPLE_ASSIGNMENT", node.idents.idents[0]);

                var assigns = new List<statement>();
                for(var i =0; i < n; i++)
                {
                    var cur = new var_def_statement(node.idents.idents[i], tn.el.expressions[i], tn.Parent.source_context);
                    assigns.Add(new var_statement(cur, node.source_context));
                }
                ReplaceStatementUsingParent(node, assigns);
            }
            else
                base.visit(node);
            
        }

        public override void visit(var_tuple_def_statement node)
        {
            if (node.inital_value is tuple_node tn)
            {
                var n = node.vars.idents.Count();
                if (n > tn.el.Count)
                    throw new SyntaxVisitorError("TOO_MANY_ELEMENTS_ON_LEFT_SIDE_OF_TUPLE_ASSIGNMENT", node.vars.idents[0]);
                var assigns = new List<var_def_statement>();
                for (var i = 0; i < n; i++)
                {
                    var cur = new var_def_statement(node.vars.idents[i], tn.el.expressions[i], tn.Parent.source_context);
                    assigns.Add(cur);
                }
                ReplaceVarTupleDefStatementUsingParent(node, assigns);
            }
            else
                base.visit(node);

        }
    }
}
