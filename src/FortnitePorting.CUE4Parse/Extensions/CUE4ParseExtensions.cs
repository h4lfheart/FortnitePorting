using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Component;
using CUE4Parse.UE4.Assets.Exports.Material.Parameters;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.i18N;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.GameplayTags;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;

namespace FortnitePorting.CUE4Parse.Extensions;

public static class CUE4ParseExtensions
{
    extension(UObject asset)
    {
        public bool TryLoadEditorData<T>(out T? editorData) where T : UObject
        {
            editorData = null;
            if (asset.Owner is not { } package)
                return false;

            editorData = package.GetExports().OfType<T>().FirstOrDefault();
            return editorData is not null;
        }

        public bool HasEditorData => asset.Owner is IoPackage { HasOptionalSegment: true };

        public string GetCleanedExportPath()
        {
            var path = asset.Owner != null ? asset.Owner.Name : string.Empty;
            path = path.SubstringBeforeLast('.');
            if (path.StartsWith('/')) path = path[1..];

            return path;
        }

        public FTransform GetAbsoluteTransformFromRootComponent()
        {
            var rootComponentLazy = asset.GetOrDefault<FPackageIndex?>("RootComponent");
            if (rootComponentLazy == null || rootComponentLazy.IsNull) return FTransform.Identity;

            var rootComponent = rootComponentLazy.Load();
            if (rootComponent is null) return FTransform.Identity;

            if (rootComponent is USceneComponent sceneComponent)
            {
                return sceneComponent.GetAbsoluteTransform();
            }

            var location = rootComponent.GetOrDefault("RelativeLocation", FVector.ZeroVector);
            var rotation = rootComponent.GetOrDefault("RelativeRotation", FRotator.ZeroRotator);
            var scale = rootComponent.GetOrDefault("RelativeScale3D", FVector.OneVector);
            return new FTransform(rotation, location, scale);
        }
    }

    extension<T>(T obj) where T : UObject
    {
        public void GatherTemplateProperties()
        {
            var current = obj;
            while (true)
            {
                current = current.Template?.Load<T>();
                if (current is null) break;

                foreach (var property in current.Properties)
                {
                    if (obj.Properties.Any(prop => prop.Name.Text.Equals(property.Name.Text))) continue;

                    obj.Properties.Add(property);
                }

                if (current.Template is null) break;
            }

            var fields = obj.GetType().GetFields();
            foreach (var field in fields)
            {
                if (field.DeclaringType == typeof(UObject)) continue;

                var targetProperty = obj.Properties.FirstOrDefault(prop => prop.Name.Text.Equals(field.Name));
                if (targetProperty is null) continue;

                field.SetValue(obj, targetProperty.Tag?.GetValue(field.FieldType));
            }
        }
    }

    extension(FGameplayTagContainer? tags)
    {
        public FName? GetValueOrDefault(string category, FName def = default)
        {
            return tags?.GameplayTags is { Length: > 0 } ? tags.Value.GetValue(category) : def;
        }

        public bool ContainsAny(params string[] check)
        {
            return tags is not null && check.Any(x => tags.ContainsAny(x));
        }

        public bool ContainsAny(string check)
        {
            return tags is not null &&
                   tags.Value.Any(x => x.TagName.Text.Contains(check, StringComparison.OrdinalIgnoreCase));
        }
    }

    extension(TIntVector3<float> vec)
    {
        public FVector ToFVector()
        {
            return new FVector(vec.X, vec.Y, vec.Z);
        }
    }

    extension(FStaticComponentMaskParameter componentMask)
    {
        public FLinearColor ToLinearColor()
        {
            return new FLinearColor
            {
                R = componentMask.R ? 1 : 0,
                G = componentMask.G ? 1 : 0,
                B = componentMask.B ? 1 : 0,
                A = componentMask.A ? 1 : 0
            };
        }
    }

    extension(AbstractFileProvider provider)
    {
        public bool TryLoadObjectExports(string path, out IEnumerable<UObject> exports)
        {
            exports = [];
            try
            {
                exports = provider.LoadPackage(path).GetExports();
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
            catch (AggregateException)
            {
                return false;
            }

            return true;
        }

        public IEnumerable<UObject> LoadAllObjects(string path)
        {
            return provider.LoadPackage(path).GetExports();
        }

        public async Task<IEnumerable<UObject>> LoadAllObjectsAsync(string path)
        {
            var package = await provider.LoadPackageAsync(path);
            return package.GetExports();
        }
    }

    extension(FPackageIndex packageIndex)
    {
        public async Task<T?> LoadOrDefaultAsync<T>(T def = default) where T : UObject
        {
            try
            {
                return await packageIndex.LoadAsync<T>();
            }
            catch (Exception)
            {
                return def;
            }
        }

        public T? LoadOrDefault<T>(T def = default) where T : UObject
        {
            return packageIndex.LoadOrDefaultAsync(def).ConfigureAwait(false).GetAwaiter().GetResult();
        }
    }

    extension(FSoftObjectPath packageIndex)
    {
        public async Task<T?> LoadOrDefaultAsync<T>(T def = default) where T : UObject
        {
            try
            {
                return await packageIndex.LoadAsync<T>();
            }
            catch (Exception)
            {
                return def;
            }
        }

        public T? LoadOrDefault<T>(T def = default) where T : UObject
        {
            return Task.Run(async () => await packageIndex.LoadOrDefaultAsync(def)).Result;
        }
    }

    extension(FInstancedStruct[] structList)
    {
        public T? GetItemOrDefault<T>(params string[] names)
        {
            foreach (var name in names)
            {
                foreach (var data in structList)
                {
                    if (data.NonConstStruct is not null && data.NonConstStruct.TryGetValue(out T obj, name))
                        return obj;
                }
            }

            return default;
        }

        public List<T> GetItems<T>(params string[] names)
        {
            var returnList = new List<T>();

            foreach (var data in structList)
            {
                if (data.NonConstStruct is not null && data.NonConstStruct.TryGetValue(out T obj, names))
                {
                    returnList.Add(obj);
                }
            }

            return returnList;
        }
    }

    extension(IPropertyHolder propertyHolder)
    {
        public T? GetAnyOrDefault<T>(params string[] names)
        {
            foreach (var name in names)
                if (propertyHolder.Properties.Any(x => x.Name.Text.Equals(name)))
                    return propertyHolder.GetOrDefault<T>(name);

            return default;
        }

        public string? GetDisplayName() => propertyHolder.GetAnyOrDefault<FText?>("DisplayName", "ItemName")?.Text;

        public List<KeyValuePair<T, int>> GetAllProperties<T>(string name)
        {
            var propertyTags = new List<FPropertyTag>();
            foreach (var property in propertyHolder.Properties)
            {
                if (property.Name.Text.Equals(name))
                {
                    propertyTags.Add(property);
                }
            }

            var values = new List<KeyValuePair<T, int>>();
            foreach (var property in propertyTags)
            {
                var propertyValue = property.Tag.GetValue<T>();
                values.Add(new KeyValuePair<T, int>(propertyValue, property.ArrayIndex));
            }

            return values;
        }

        public string? GetObjectPath(params string[] names)
        {
            foreach (var name in names)
            {
                if (propertyHolder.TryGetValue(out FSoftObjectPath softPath, name) && !softPath.AssetPathName.IsNone)
                    return softPath.AssetPathName.Text;

                if (propertyHolder.TryGetValue(out FPackageIndex index, name) && !index.IsNull)
                {
                    var path = index.ResolvedObject?.GetPathName();
                    if (!string.IsNullOrEmpty(path))
                        return path;
                }
            }

            return null;
        }

        public string? GetDataListObjectPath(params string[] names)
        {
            if (!propertyHolder.TryGetValue(out FInstancedStruct[] dataList, "DataList"))
                return null;

            foreach (var name in names)
            {
                foreach (var data in dataList)
                {
                    if (data.NonConstStruct is null) continue;

                    var path = data.NonConstStruct.GetObjectPath(name);
                    if (path is not null) return path;
                }
            }

            return null;
        }

        public T? GetDataListItem<T>(params string[] names)
        {
            return propertyHolder.TryGetValue(out FInstancedStruct[] dataList, "DataList")
                ? dataList.GetItemOrDefault<T>(names)
                : default;
        }

        public List<T> GetDataListItems<T>(params string[] names)
        {
            return propertyHolder.TryGetValue(out FInstancedStruct[] dataList, "DataList")
                ? dataList.GetItems<T>(names)
                : [];
        }

        public T? GetByteEnum<T>(string propertyName) where T : unmanaged
        {
            return propertyHolder.TryGetValue(out sbyte byteData, propertyName)
                ? (T) Enum.ToObject(typeof(T), byteData)
                : null;
        }

        public T? GetFNameEnum<T>(string propertyName) where T : unmanaged
        {
            return propertyHolder.TryGetValue(out FName nameData, propertyName) &&
                   Enum.TryParse<T>(nameData.Text.SubstringAfter("::"), out var enumType)
                ? enumType
                : null;
        }

        public T GetEnumOrDefault<T>(string propertyName, T def = default) where T : unmanaged
        {
            return propertyHolder.GetFNameEnum<T>(propertyName) 
                   ?? propertyHolder.GetByteEnum<T>(propertyName)
                   ?? propertyHolder.GetOrDefault(propertyName, def);
        }
    }

    extension(FColor color)
    {
        public FLinearColor ToLinearColor()
        {
            return new FLinearColor(
                MathF.Pow((float) color.R / byte.MaxValue, 2.2f),
                MathF.Pow((float) color.G / byte.MaxValue, 2.2f),
                MathF.Pow((float) color.B / byte.MaxValue, 2.2f),
                MathF.Pow((float) color.A / byte.MaxValue, 2.2f));
        }
    }

    extension(USceneComponent component)
    {
        public FTransform GetAbsoluteTransform()
        {
            var result = new FTransform(component.RelativeRotation, component.RelativeLocation,
                component.RelativeScale3D);
            for (var attachParent = GetAttachParent(component);
                 attachParent != null;
                 attachParent = attachParent.GetAttachParent())
            {
                result *= new FTransform(attachParent.RelativeRotation, attachParent.RelativeLocation,
                    attachParent.RelativeScale3D);
            }

            return result;
        }

        public USceneComponent? GetAttachParent()
        {
            return component.GetOrDefault("AttachParent", new FPackageIndex()).Load<USceneComponent>();
        }
    }
}
