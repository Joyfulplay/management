package local.timeflow

import android.content.Context
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper

/** Opt-in history. Keep one committed cutoff so interrupted imports are retried. */
class UsageArchive(context:Context):SQLiteOpenHelper(context,"usage-history.db",null,1){
    override fun onCreate(db:SQLiteDatabase){
        db.execSQL("CREATE TABLE segments(a INTEGER,b INTEGER,pkg TEXT,PRIMARY KEY(a,pkg))")
        db.execSQL("CREATE INDEX by_end ON segments(b)")
        db.execSQL("CREATE TABLE cursor_state(t INTEGER)")
    }
    override fun onUpgrade(db:SQLiteDatabase,old:Int,new:Int){}
    fun cutoff():Long=readableDatabase.rawQuery("SELECT t FROM cursor_state",null).use{
        if(it.moveToFirst())it.getLong(0) else 0L
    }
    fun append(expected:Long,end:Long,parts:List<Piece>){
        val db=writableDatabase
        db.beginTransaction()
        try{
            if(cutoff()!=expected)return
            for(p in parts){
                db.execSQL("INSERT OR REPLACE INTO segments VALUES(?,?,?)",arrayOf(p.start,p.end,p.title))
            }
            db.execSQL("DELETE FROM cursor_state")
            db.execSQL("INSERT INTO cursor_state VALUES(?)",arrayOf(end))
            db.setTransactionSuccessful()
        }finally{db.endTransaction()}
    }
    fun read(start:Long,end:Long):List<Piece>{
        val result=mutableListOf<Piece>()
        readableDatabase.rawQuery("SELECT a,b,pkg FROM segments WHERE b>? AND a<? ORDER BY a",arrayOf(start.toString(),end.toString())).use{
            while(it.moveToNext()){
                val part=Piece(it.getLong(0),it.getLong(1),it.getString(2)).clip(start,end)?:continue
                val last=result.lastOrNull()
                if(last!=null&&last.title==part.title&&last.end==part.start)result[result.lastIndex]=last.copy(end=part.end)
                else result.add(part)
            }
        }
        return result
    }
}
