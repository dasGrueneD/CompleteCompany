using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine.Bindings;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

public static class ReflectionUtils
{
	internal static Delegate FastGetter(this FieldInfo field)
	{
		if ((object)field == null)
		{
			throw new ArgumentNullException("field");
		}
		string name = field.ReflectedType.FullName + ".get_" + field.Name;
		DynamicMethod dynamicMethod = new DynamicMethod(name, field.FieldType, new Type[1] { field.DeclaringType }, restrictedSkipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		if (field.IsStatic)
		{
			iLGenerator.Emit(OpCodes.Ldsfld, field);
		}
		else
		{
			iLGenerator.Emit(OpCodes.Ldarg_0);
			iLGenerator.Emit(OpCodes.Ldfld, field);
		}
		iLGenerator.Emit(OpCodes.Ret);
		if (field.IsStatic)
		{
			return dynamicMethod.CreateDelegate(Expression.GetFuncType(field.FieldType));
		}
		return dynamicMethod.CreateDelegate(Expression.GetFuncType(field.DeclaringType, field.FieldType));
	}

	internal static Delegate FastSetter(this FieldInfo field)
	{
		if ((object)field == null)
		{
			throw new ArgumentNullException("field");
		}
		string name = field.ReflectedType.FullName + ".get_" + field.Name;
		DynamicMethod dynamicMethod = new DynamicMethod(name, field.FieldType, new Type[2] { field.DeclaringType, field.FieldType }, restrictedSkipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		if (field.IsStatic)
		{
			iLGenerator.Emit(OpCodes.Ldarg_1);
			iLGenerator.Emit(OpCodes.Stsfld, field);
		}
		else
		{
			iLGenerator.Emit(OpCodes.Ldarg_0);
			iLGenerator.Emit(OpCodes.Ldarg_1);
			iLGenerator.Emit(OpCodes.Stfld, field);
		}
		iLGenerator.Emit(OpCodes.Ldarg_1);
		iLGenerator.Emit(OpCodes.Ret);
		if (field.IsStatic)
		{
			return dynamicMethod.CreateDelegate(Expression.GetFuncType(field.FieldType, field.FieldType));
		}
		return dynamicMethod.CreateDelegate(Expression.GetFuncType(field.DeclaringType, field.FieldType, field.FieldType));
	}
}
