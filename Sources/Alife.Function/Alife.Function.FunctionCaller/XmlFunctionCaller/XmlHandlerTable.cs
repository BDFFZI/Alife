using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.FunctionCaller;

public class XmlHandlerTable
{
    // Post-dispatch notifications contain no arguments or execution context.
    public event Action<string>? FunctionCompleted;
    public IReadOnlyList<XmlHandler> GetAllHandlers()
    {
        lock (syncRoot)
            return xmlHandlers.ToArray();
    }
    public IReadOnlyList<XmlHandler>? GetHandlersOfFunction(string functionName)
    {
        lock (syncRoot)
            return functionToHandler.TryGetValue(functionName, out List<XmlHandler>? handlers)
                ? handlers.ToArray()
                : null;
    }
    public bool IsParallelFunction(string functionName)
    {
        lock (syncRoot)
            return parallelFunctionCounts.ContainsKey(functionName);
    }

    public void Register(XmlHandler handler)
    {
        lock (syncRoot)
        {
            if (xmlHandlers.Contains(handler))
                return;

            xmlHandlers.Add(handler);
            foreach (XmlFunction xmlFunction in handler.Functions)
            {
                if (xmlFunctions.TryGetValue(xmlFunction.Name, out List<XmlFunction>? xmlFunctionGroup) == false)
                {
                    xmlFunctionGroup = new List<XmlFunction>();
                    xmlFunctions[xmlFunction.Name] = xmlFunctionGroup;
                }

                int insertIndex = xmlFunctionGroup.Count;
                for (int index = 0; index < xmlFunctionGroup.Count; index++)
                {
                    if (xmlFunctionGroup[index].Order > xmlFunction.Order)
                    {
                        insertIndex = index;
                        break;
                    }
                }
                xmlFunctionGroup.Insert(insertIndex, xmlFunction);

                if (functionToHandler.TryGetValue(xmlFunction.Name, out List<XmlHandler>? xmlHandlerGroup) == false)
                {
                    xmlHandlerGroup = new List<XmlHandler>();
                    functionToHandler[xmlFunction.Name] = xmlHandlerGroup;
                }
                if (xmlHandlerGroup.Contains(handler) == false)
                    xmlHandlerGroup.Add(handler);

                if (xmlFunction.Parallel)
                    AddCount(parallelFunctionCounts, xmlFunction.Name);

                foreach (XmlParameter parameter in xmlFunction.Parameters)
                {
                    if (parameter.IsXmlForm)
                        AddCount(xmlFormCounts, parameter.Name);
                }
            }
        }
    }
    public void Unregister(XmlHandler handler)
    {
        lock (syncRoot)
        {
            int handlerIndex = xmlHandlers.IndexOf(handler);
            if (handlerIndex < 0)
                return;
            xmlHandlers.RemoveAt(handlerIndex);

            foreach (XmlFunction xmlFunction in handler.Functions)
            {
                if (xmlFunctions.TryGetValue(xmlFunction.Name, out List<XmlFunction>? xmlFunctionGroup))
                {
                    int functionIndex = xmlFunctionGroup.FindIndex(function => ReferenceEquals(function, xmlFunction));
                    if (functionIndex >= 0)
                        xmlFunctionGroup.RemoveAt(functionIndex);
                    if (xmlFunctionGroup.Count == 0)
                        xmlFunctions.Remove(xmlFunction.Name);
                }

                if (functionToHandler.TryGetValue(xmlFunction.Name, out List<XmlHandler>? xmlHandlerGroup))
                {
                    xmlHandlerGroup.Remove(handler);
                    if (xmlHandlerGroup.Count == 0)
                        functionToHandler.Remove(xmlFunction.Name);
                }

                if (xmlFunction.Parallel)
                    RemoveCount(parallelFunctionCounts, xmlFunction.Name);

                foreach (XmlParameter parameter in xmlFunction.Parameters)
                {
                    if (parameter.IsXmlForm)
                        RemoveCount(xmlFormCounts, parameter.Name);
                }

                disabledFunctions.Remove(xmlFunction);
            }
        }
    }

    /// <summary>
    /// 取消被禁用的函数
    /// </summary>
    /// <param name="function"></param>
    public void EnableFunction(XmlFunction function)
    {
        lock (syncRoot)
            disabledFunctions.Remove(function);
    }
    /// <summary>
    /// 被禁用的函数将被跳过执行
    /// </summary>
    /// <param name="function"></param>
    public void DisableFunction(XmlFunction function)
    {
        lock (syncRoot)
            disabledFunctions.Add(function);
    }

    public async Task Handle(string name, XmlContext tagContext, CancellationToken cancellationToken = default)
    {
        XmlFunction[] xmlFunctionGroup;
        lock (syncRoot)
        {
            if (xmlFunctions.TryGetValue(name, out List<XmlFunction>? functions) == false || functions.Count == 0)
            {
                if (xmlFormCounts.ContainsKey(name))
                    return;
                throw new Exception($"环境中没有<{name}/>，请停止使用");
            }

            List<XmlFunction> enabledFunctions = new(functions.Count);
            foreach (XmlFunction xmlFunction in functions)
            {
                if (disabledFunctions.Contains(xmlFunction) == false)
                    enabledFunctions.Add(xmlFunction);
            }
            xmlFunctionGroup = enabledFunctions.ToArray();
        }

        bool executed = false;
        foreach (XmlFunction xmlFunction in xmlFunctionGroup)
        {
            await xmlFunction.Invoker(tagContext, cancellationToken);
            executed = true;
        }

        if (executed == false || cancellationToken.IsCancellationRequested ||
            tagContext.CallMode is not (CallMode.OneShot or CallMode.Closing) || FunctionCompleted is not { } observers) return;
        foreach (Action<string> observer in observers.GetInvocationList().Cast<Action<string>>())
        {
            try { observer(name); }
            catch (Exception exception) { AlifeLog.LogError(exception); }
        }
    }

    static void AddCount(Dictionary<string, int> counts, string name)
    {
        counts[name] = counts.GetValueOrDefault(name) + 1;
    }
    static void RemoveCount(Dictionary<string, int> counts, string name)
    {
        int count = counts.GetValueOrDefault(name);
        if (count <= 1)
            counts.Remove(name);
        else
            counts[name] = count - 1;
    }

    readonly Lock syncRoot = new();
    readonly List<XmlHandler> xmlHandlers = new();
    readonly Dictionary<string, List<XmlFunction>> xmlFunctions = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, List<XmlHandler>> functionToHandler = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<XmlFunction> disabledFunctions = new();
    readonly Dictionary<string, int> xmlFormCounts = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, int> parallelFunctionCounts = new(StringComparer.OrdinalIgnoreCase);
}
