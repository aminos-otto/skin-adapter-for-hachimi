using System;
using System.Collections.Generic;

namespace NightreignModLauncher.Infrastructure {
    public class DataPaths { public DataPaths(string root){} }
    namespace Services {
        public class SkinService {
            public SkinService(DataPaths paths){}
            public object UserInspect(string path,string game){
#if UPDATED
                return new {version=2};
#else
                return new {version=1};
#endif
            }
#if !INCOMPATIBLE
            public object UserImport(string path,IReadOnlyList<ValueTuple<string,string>> chosen,string game){
                return new object();
            }
#endif
        }
    }
}
