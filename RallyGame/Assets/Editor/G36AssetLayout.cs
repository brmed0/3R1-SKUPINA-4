using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using System.IO;
using System.Linq;
internal static class G36AssetLayout
{
    const string report = "C:/Users/rossi/Documents/Codex/2026-11-25/ok/work/g36-layout-complete.txt";
    const string root = "Assets/Car/";
    const string prefab = root+"1GMW_G36/G36.prefab";
    [InitializeOnLoadMethod] static void Queue() {
        if(!File.Exists(report))EditorApplication.delayCall+=Apply;
    }
    static void Move(string oldName,string newName){
        string from=root+oldName,to=root+newName;
        if(!File.Exists(from)&&!Directory.Exists(from))return;
        if(Directory.Exists(to)||File.Exists(to))throw new System.Exception("Destination exists "+to);
        string id=AssetDatabase.AssetPathToGUID(from);
        string err=AssetDatabase.MoveAsset(from,to);
        if(err.Length>0||id!=AssetDatabase.AssetPathToGUID(to))throw new System.Exception(err+" "+from);
        File.AppendAllText(report,to+" "+id+"\n");
    }
    static void Apply(){
        if(File.Exists(report))return;
        if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating || EditorApplication.isCompiling){EditorApplication.delayCall+=Apply;return;}
        try{
            var car=AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
            if(!car || !car.GetComponent<G36Visuals>())throw new System.Exception("Waiting for car import");
            var scene=SceneManager.GetActiveScene();
            File.WriteAllText(report,scene.path+" dirty="+scene.isDirty+"\n");
            if(!AssetDatabase.IsValidFolder(root+"Legacy"))AssetDatabase.CreateFolder("Assets/Car","Legacy");
            if(!AssetDatabase.IsValidFolder(root+"Legacy/2108"))AssetDatabase.CreateFolder(root+"Legacy","2108");
            AssetDatabase.StartAssetEditing();
            try{
                Move("0GMW","Legacy/0GMW");
                Move("GMV","Legacy/GMV");
                Move("GMW-20261209T172951Z-1-001","Legacy/GMW December");
                Move("2108rally.blend","Legacy/2108/2108rally.blend");
                Move("Textures","Legacy/2108/Textures");
            }finally{AssetDatabase.StopAssetEditing();}
            var live=scene.GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<G36Visuals>(true)).FirstOrDefault(c=>c.gameObject.activeInHierarchy);
            File.AppendAllText(report,"Live "+(live?live.name:"none")+"\n");
            foreach(string stage in new[]{"randomshit","Pine Ridge","Pine Ridge Proving Ground"}){
                var sc=UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/"+stage+".unity");
                try{
                    var model=sc.GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<G36Visuals>(true)).Single();
                    var meshes=model.GetComponentsInChildren<MeshRenderer>(true);
                    var controller=model.GetComponentInParent<WhellContoll>(true);
                    if(!controller || !model.steeringWheel || !model.rpmNeedle || !model.speedNeedle || model.calipers.Any(c=>!c) || meshes.Any(r=>!r.sharedMaterial||!r.GetComponent<MeshFilter>().sharedMesh||r.sharedMaterial.shader.name.Contains("Error")))throw new System.Exception("Invalid visual on "+stage);
                    File.AppendAllText(report,stage+" "+meshes.Length+" renderers, "+model.GetComponentsInChildren<LODGroup>().Length+" tire groups, "+controller.name+"\n");
                }finally{UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(sc);}
            }
            if(live&&SceneView.lastActiveSceneView){
                var t=live.transform;
                SceneView.lastActiveSceneView.LookAt(t.TransformPoint(0,.45f,0),t.rotation*Quaternion.LookRotation(new Vector3(.65f,-.27f,-1f)),3.1f,false,true);
            }
            EditorGUIUtility.PingObject(car);
            File.AppendAllText(report,"Complete dirty="+scene.isDirty+"\n");
        }catch(System.Exception e){File.AppendAllText(report,e.ToString());}
    }
}
