using System;
using System.Reflection;

namespace LethalFlow.Ext.Matty.IL;

public static class ReflectionExtensions
{
	public static MethodInfo GetGenericMethod(this Type type, string name, Type[] parameters, Type[] genericArgs)
	{
		MethodInfo[] methods = type.GetMethods();
		MethodInfo[] array = methods;
		foreach (MethodInfo methodInfo in array)
		{
			if (!(methodInfo.Name != name) && methodInfo.IsGenericMethodDefinition)
			{
				return methodInfo.MakeGenericMethod(genericArgs);
			}
		}
		return null;
	}
}
