using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System;
using System.Linq;
using System.IO;
using System.Reflection;
internal static class G36RigAudit{
 const string report="C:/Users/rossi/Documents/Codex/2026-11-25/ok/work/rig36b.txt";
 static void Log(string s){File.AppendAllText(report,s+"\n");}
 [InitializeOnLoadMethod] static void Queue(){if(!File.Exists(report))EditorApplication.delayCall+=Test;}
 static void Test(){
 if(File.Exists(report))return;
 if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Test;return;}
 try{
  Log("Start");
  foreach(string level in new[]{"randomshit","Pine Ridge","Pine Ridge Proving Ground"}){
   Scene sc=EditorSceneManager.OpenPreviewScene("Assets/Scenes/"+level+".unity");
   try{
    var t=sc.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).Single(a=>a.name=="FL_Wheel");
    var car=t.parent;var ctrl=car.GetComponentsInParent<MonoBehaviour>(true).Single(m=>m&&m.GetType().Name=="WhellContoll");
    var root=ctrl.transform;var so=new SerializedObject(ctrl);
    Log(level+" active="+root.gameObject.activeInHierarchy+" "+ctrl.enabled+" scale "+root.lossyScale+" meshes "+car.GetComponentsInChildren<MeshRenderer>().Length);
    foreach(var k in new[]{"frontLeft","frontRight","backLeft","backRight"}){
      var col=(WheelCollider)so.FindProperty(k).objectReferenceValue;var mesh=(Transform)so.FindProperty(k+"Mesh").objectReferenceValue;
      Log(k+" mount="+root.InverseTransformPoint(col.transform.TransformPoint(col.center)).ToString("F4")+" mesh="+mesh.name+" "+root.InverseTransformPoint(mesh.position).ToString("F4"));
    }
    var flags=BindingFlags.Instance|BindingFlags.NonPublic;var type=ctrl.GetType();
    type.GetMethod("Awake",flags).Invoke(ctrl,null);
    var hubs=(Transform[])type.GetField("meshes",flags).GetValue(ctrl);
    var wheels=(WheelCollider[])type.GetField("wheels",flags).GetValue(ctrl);
    for(int i=0;i<4;i++){
     var local=root.InverseTransformPoint(wheels[i].transform.TransformPoint(wheels[i].center));var vis=root.InverseTransformPoint(hubs[i].position);
     if(Math.Abs(local.x-vis.x)>.01f||Math.Abs(local.z-vis.z)>.012f)throw new Exception("Crossed wheel "+hubs[i].name);
     var tire=hubs[i].Find(hubs[i].name.Substring(0,2)+"_Tire").GetComponent<Renderer>();
     var initial=hubs[i].localRotation;
     hubs[i].localRotation=Quaternion.Euler(68,i<2?22:0,0);
     if(Vector3.Distance(tire.bounds.center,hubs[i].position)>.001f)throw new Exception("Off-center tire");
     hubs[i].localRotation=initial;
     Log(i+" "+hubs[i].name+" horizontal offset="+(local.x-vis.x).ToString("F4")+" z="+(local.z-vis.z).ToString("F4"));
    }
    var r=car.GetComponentsInChildren<MeshRenderer>(true);if(r.Any(x=>!x.sharedMaterial||!x.GetComponent<MeshFilter>().sharedMesh))throw new Exception("Car missing render assets");
   }finally{EditorSceneManager.ClosePreviewScene(sc);}
  }
  Log("Done");
 }catch(Exception e){Log(e.ToString());}
 }
}
