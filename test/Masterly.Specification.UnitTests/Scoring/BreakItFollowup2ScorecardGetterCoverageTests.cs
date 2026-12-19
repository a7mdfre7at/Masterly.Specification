using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Which get-only properties a threshold guards (FC9), by what the instructions of the getter can run. The last two are
/// emitted, because the C# compiler does not write those instructions here.
/// </summary>
public class BreakItFollowup2ScorecardGetterCoverageTests
{
    private abstract class Shape
    {
        public abstract int Area { get; }
    }

    private sealed class Reading(int kind)
    {
        private readonly int _kind = kind;

        // A switch, branches, and constants of every size, and no call of code outside the framework.
        public double Factor
        {
            get
            {
                long big = _kind > 100 ? 9_000_000_000L : 70_000L;
                double factor;
                switch (_kind)
                {
                    case 0: factor = 1.5; break;
                    case 1: factor = 2.5; break;
                    case 2: factor = 200; break;
                    case 3: factor = Math.Sqrt(big); break;
                    default: factor = big; break;
                }

                for (int i = 0; i < _kind; i++)
                    factor += i;

                return factor;
            }
        }
    }

    private static string Threshold<T>(Expression<Func<T, bool>> criterion) =>
        Scorecard.For<T>().Add(criterion, 5, "Criterion").AtLeast(5).ToExpression().ToString();

    [Fact]
    public void An_Abstract_Getter_Should_Be_Guarded()
    {
        Threshold<Shape>(s => s.Area > 1).ShouldContain("Ask");
    }

    [Fact]
    public void A_Getter_That_Only_Computes_Should_Not_Be_Guarded()
    {
        Threshold<Reading>(r => r.Factor > 1).ShouldNotContain("Ask");
        Scorecard.For<Reading>().Add(r => r.Factor > 1, 5, "Factor").AtLeast(5).IsSatisfiedBy(new Reading(2)).ShouldBeTrue();
    }

    private static int Seven() => 7;

    // A class with one get-only property, Value, whose getter holds the given instructions.
    private static Type Emit(Action<TypeBuilder, ILGenerator> body)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("EmittedGetters"), AssemblyBuilderAccess.Run);
        TypeBuilder type = assembly.DefineDynamicModule("EmittedGetters").DefineType("Emitted", TypeAttributes.Public);
        MethodBuilder getter = type.DefineMethod("get_Value",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName, typeof(int), Type.EmptyTypes);
        body(type, getter.GetILGenerator());
        type.DefineProperty("Value", PropertyAttributes.None, typeof(int), null).SetGetMethod(getter);
        return type.CreateType();
    }

    private static string ThresholdOver(Type type)
    {
        ParameterExpression item = Expression.Parameter(type, "x");
        LambdaExpression criterion = Expression.Lambda(Expression.Equal(Expression.Property(item, "Value"), Expression.Constant(7)), item);
        return (string)typeof(BreakItFollowup2ScorecardGetterCoverageTests)
            .GetMethod(nameof(Threshold), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type).Invoke(null, [criterion])!;
    }

    [Fact]
    public void A_Getter_That_Calls_Through_A_Function_Pointer_Should_Be_Guarded()
    {
        nint pointer = typeof(BreakItFollowup2ScorecardGetterCoverageTests)
            .GetMethod(nameof(Seven), BindingFlags.NonPublic | BindingFlags.Static)!.MethodHandle.GetFunctionPointer();
        Type type = Emit((builder, il) =>
        {
            il.Emit(OpCodes.Ldsfld, builder.DefineField("Pointer", typeof(nint), FieldAttributes.Public | FieldAttributes.Static));
            il.EmitCalli(OpCodes.Calli, CallingConventions.Standard, typeof(int), Type.EmptyTypes, null);
            il.Emit(OpCodes.Ret);
        });
        type.GetField("Pointer")!.SetValue(null, pointer);

        type.GetProperty("Value")!.GetValue(Activator.CreateInstance(type)).ShouldBe(7);
        ThresholdOver(type).ShouldContain("Ask");
    }

    [Fact]
    public void A_Getter_With_A_Long_Form_Local_Should_Not_Be_Guarded()
    {
        Type type = Emit((_, il) =>
        {
            il.DeclareLocal(typeof(int));
            il.Emit(OpCodes.Ldc_I4, 7);
            il.Emit(OpCodes.Stloc, (short)0);
            il.Emit(OpCodes.Ldloc, (short)0);
            il.Emit(OpCodes.Ret);
        });

        type.GetProperty("Value")!.GetValue(Activator.CreateInstance(type)).ShouldBe(7);
        ThresholdOver(type).ShouldNotContain("Ask");
    }
}
